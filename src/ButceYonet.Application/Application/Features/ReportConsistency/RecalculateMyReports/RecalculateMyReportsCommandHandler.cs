using System.Net;
using AutoMapper;
using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.Shared;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Domain.Exceptions;
using ButceYonet.Application.Infrastructure.Configuration;
using ButceYonet.Application.Infrastructure.Data;
using DotBoil.Caching;
using DotBoil.Entities;
using DotBoil.Localization;
using DotBoil.Parameter;

namespace ButceYonet.Application.Application.Features.ReportConsistency.RecalculateMyReports;

/// <summary>
/// Kullanıcı tetiklemeli yeniden hesaplama. Gece job'ıyla aynı kontrol ve onarım kodunu kullanır, Mode'dan bağımsız onarır.
/// Kullanıcı başına 24 saatte bir. Bkz. docs/report-consistency-check.md › 10.
/// </summary>
public class RecalculateMyReportsCommandHandler : BaseHandler<RecalculateMyReportsCommand, BaseResponse>
{
    private static readonly TimeSpan Cooldown = TimeSpan.FromHours(24);

    private readonly ButceYonetDbContext _context;
    private readonly IReportConsistencyService _consistencyService;

    public RecalculateMyReportsCommandHandler(
        ICache cache,
        IUser user,
        IMapper mapper,
        ILocalize localize,
        IParameterManager parameter,
        IUserPlanValidator userPlanValidator,
        ButceYonetDbContext context,
        IReportConsistencyService consistencyService)
        : base(cache, user, mapper, localize, parameter, userPlanValidator)
    {
        _context = context;
        _consistencyService = consistencyService;
    }

    public override async Task<BaseResponse> ExecuteRequest(RecalculateMyReportsCommand request, CancellationToken cancellationToken)
    {
        var lockKey = $"DotBoil:ButceYonet:Report:Recalculate:{_user.Id}";

        if (await _cache.KeyExistsAsync(lockKey))
            throw new BusinessRuleException("Raporların yakın zamanda yeniden hesaplandı.");

        // Kilit işten önce konur: aynı anda gelen ikinci istek de reddedilir. İş tamamlanmazsa kaldırılır.
        await _cache.SetAsync(lockKey, AppTime.Now, Cooldown);

        try
        {
            var settings = await ReportConsistencySettings.LoadAsync(_parameter);

            var run = new ReportConsistencyRun { StartedAt = AppTime.Now, Mode = ReportConsistencyMode.UserTriggered };
            _context.ReportConsistencyRuns.Add(run);
            await _context.SaveChangesAsync(cancellationToken);

            var outcome = await _consistencyService.ProcessUserAsync(
                run.Id, _user.Id, repair: true, settings.MaxRepairBucketsPerUser, cancellationToken);

            if (outcome.InFlight)
            {
                run.SkippedUserCount = 1;
                run.FinishedAt = AppTime.Now;
                _context.ReportConsistencyRuns.Update(run);
                await _context.SaveChangesAsync(cancellationToken);

                // Bu durumda 24 saatlik kilit konmaz (bölüm 10).
                await _cache.RemoveAsync(lockKey);
                throw new BusinessRuleException("Son işlemlerin henüz işleniyor. Birkaç dakika sonra tekrar dene.");
            }

            run.CheckedUserCount = 1;
            run.MismatchedUserCount = outcome.MismatchedBucketCount > 0 ? 1 : 0;
            run.MismatchedBucketCount = outcome.MismatchedBucketCount;
            run.RepairedBucketCount = outcome.RepairedBucketCount;
            run.DuplicateBucketCount = outcome.DuplicateBucketCount;
            run.TotalAbsoluteDiff = outcome.TotalAbsoluteDiff;
            run.FinishedAt = AppTime.Now;
            // Servis aynı DbContext'in change tracker'ını temizliyor; run yeniden bağlanır.
            _context.ReportConsistencyRuns.Update(run);
            await _context.SaveChangesAsync(cancellationToken);

            return BaseResponse.Response(new RecalculateReportsResultDto
            {
                CheckedBucketCount = outcome.CheckedBucketCount,
                MismatchedBucketCount = outcome.MismatchedBucketCount,
                RepairedBucketCount = outcome.RepairedBucketCount,
                LimitExceeded = outcome.LimitExceeded
            }, HttpStatusCode.OK);
        }
        catch (Exception ex) when (ex is not BusinessRuleException)
        {
            await _cache.RemoveAsync(lockKey);
            throw;
        }
    }
}
