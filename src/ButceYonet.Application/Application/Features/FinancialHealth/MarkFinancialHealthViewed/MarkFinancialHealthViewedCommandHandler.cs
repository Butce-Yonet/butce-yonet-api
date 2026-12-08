using System.Net;
using AutoMapper;
using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Infrastructure.Data;
using DotBoil.Caching;
using DotBoil.Entities;
using DotBoil.Localization;
using DotBoil.Parameter;
using Microsoft.EntityFrameworkCore;

namespace ButceYonet.Application.Application.Features.FinancialHealth.MarkFinancialHealthViewed;

/// <summary>Son kaydın ViewedAt'ini ilk çağrıda yazar; sonraki çağrılar no-op (metrik).</summary>
public class MarkFinancialHealthViewedCommandHandler : BaseHandler<MarkFinancialHealthViewedCommand, BaseResponse>
{
    private readonly ButceYonetDbContext _context;

    public MarkFinancialHealthViewedCommandHandler(
        ICache cache,
        IUser user,
        IMapper mapper,
        ILocalize localize,
        IParameterManager parameter,
        IUserPlanValidator userPlanValidator,
        ButceYonetDbContext context)
        : base(cache, user, mapper, localize, parameter, userPlanValidator)
    {
        _context = context;
    }

    public override async Task<BaseResponse> ExecuteRequest(MarkFinancialHealthViewedCommand request, CancellationToken cancellationToken)
    {
        var latestId = await _context.FinancialHealthScores
            .AsNoTracking()
            .Where(s => !s.IsDeleted && s.UserId == _user.Id)
            .OrderByDescending(s => s.Period)
            .Select(s => (int?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (latestId.HasValue)
        {
            var now = DateTime.UtcNow;
            await _context.FinancialHealthScores
                .Where(s => s.Id == latestId.Value && s.ViewedAt == null)
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.ViewedAt, now), cancellationToken);
        }

        return BaseResponse.Response(new { }, HttpStatusCode.OK);
    }
}
