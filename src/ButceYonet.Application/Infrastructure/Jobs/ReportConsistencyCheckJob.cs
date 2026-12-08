using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.Shared;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Infrastructure.Configuration;
using ButceYonet.Application.Infrastructure.Data;
using DotBoil.Parameter;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ButceYonet.Application.Infrastructure.Jobs;

// Rapor tablolarının işlem tablosuyla tutarlılığını gece kontrol eder. Bkz. docs/report-consistency-check.md › 7.
//
// Saatte bir uyanır. 04:00-08:00 (TR) arasında, o gün 04:00'ten sonra tur yapılmadıysa bir tur çalıştırır:
//   - Son 48 saatte işlemi değişen kullanıcılar + UserId % SliceCount == yılın günü % SliceCount olanlar
//   - Mode = ReportOnly: farklar ReportConsistencyIssues'a yazılır; AutoRepair: farklı günler de yeniden yazılır
// ForceUserIds doluysa pencere ve günlük sınır atlanır; her uyanışta sadece o kullanıcılar kontrol edilir.
public class ReportConsistencyCheckJob : BackgroundService
{
    private const int RunStartHour = 4;
    private const int RunEndHour = 8;
    private const int RetentionDays = 90;
    private const double AlertMismatchRatio = 0.01;
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private static readonly TimeSpan RecentWindow = TimeSpan.FromHours(48);

    private readonly ILogger<ReportConsistencyCheckJob> _logger;
    private readonly IServiceProvider _serviceProvider;

    public ReportConsistencyCheckJob(ILogger<ReportConsistencyCheckJob> logger, IServiceProvider serviceProvider)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Report consistency check job cancelled.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Report consistency check job failed.");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var scope = _serviceProvider.CreateScope();
        var sp = scope.ServiceProvider;

        var settings = await ReportConsistencySettings.LoadAsync(sp.GetRequiredService<IParameterManager>());
        if (!settings.IsActive)
            return;

        var context = sp.GetRequiredService<ButceYonetDbContext>();
        var now = AppTime.Now;
        var forced = settings.ForceUserIds.Count > 0;

        if (!forced)
        {
            if (now.Hour < RunStartHour || now.Hour >= RunEndHour)
                return;

            var todayStart = now.Date.AddHours(RunStartHour);
            var alreadyRan = await context.ReportConsistencyRuns
                .AnyAsync(r => !r.IsDeleted && r.StartedAt >= todayStart && r.Mode != ReportConsistencyMode.UserTriggered, ct);
            if (alreadyRan)
                return;
        }

        await CleanupAsync(context, now, ct);

        var userIds = forced ? settings.ForceUserIds : await SelectUsersAsync(context, settings, now, ct);

        var run = new ReportConsistencyRun { StartedAt = now, Mode = settings.Mode };
        context.ReportConsistencyRuns.Add(run);
        await context.SaveChangesAsync(ct);

        var mismatchedUsers = 0;
        var repair = settings.Mode == ReportConsistencyMode.AutoRepair;

        foreach (var userId in userIds)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                // Kullanıcı başına ayrı scope: bir kullanıcının hatası ya da change tracker'ı diğerlerini etkilemez.
                using var userScope = _serviceProvider.CreateScope();
                var service = userScope.ServiceProvider.GetRequiredService<IReportConsistencyService>();
                var outcome = await service.ProcessUserAsync(run.Id, userId, repair, settings.MaxRepairBucketsPerUser, ct);

                if (outcome.InFlight)
                {
                    run.SkippedUserCount++;
                    continue;
                }

                run.CheckedUserCount++;
                run.MismatchedBucketCount += outcome.MismatchedBucketCount;
                run.RepairedBucketCount += outcome.RepairedBucketCount;
                run.DuplicateBucketCount += outcome.DuplicateBucketCount;
                run.TotalAbsoluteDiff += outcome.TotalAbsoluteDiff;
                if (outcome.MismatchedBucketCount > 0)
                    mismatchedUsers++;

                if (outcome.LimitExceeded && repair)
                    _logger.LogWarning("Report consistency: user {UserId} has {Count} mismatched buckets (limit {Limit}); not repaired.",
                        userId, outcome.MismatchedBucketCount, settings.MaxRepairBucketsPerUser);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                run.FailedUserCount++;
                _logger.LogError(ex, "Report consistency check failed for user {UserId}.", userId);
            }
        }

        run.MismatchedUserCount = mismatchedUsers;
        run.FinishedAt = AppTime.Now;
        await context.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Report consistency run {RunId} ({Mode}) finished in {Duration}: checked {Checked} users, skipped {Skipped}, failed {Failed}, " +
            "mismatched {MismatchedUsers} users / {MismatchedBuckets} buckets, repaired {Repaired} buckets, duplicate buckets {Duplicates}, total abs diff {Diff}.",
            run.Id, run.Mode, run.FinishedAt - run.StartedAt, run.CheckedUserCount, run.SkippedUserCount, run.FailedUserCount,
            run.MismatchedUserCount, run.MismatchedBucketCount, run.RepairedBucketCount, run.DuplicateBucketCount, run.TotalAbsoluteDiff);

        if (run.CheckedUserCount > 0 && (double)run.MismatchedUserCount / run.CheckedUserCount > AlertMismatchRatio)
        {
            _logger.LogError(
                "Report consistency alert: {MismatchedUsers} of {Checked} checked users ({Ratio:P1}) have report mismatches (run {RunId}).",
                run.MismatchedUserCount, run.CheckedUserCount, (double)run.MismatchedUserCount / run.CheckedUserCount, run.Id);
        }
    }

    private static async Task<IReadOnlyList<int>> SelectUsersAsync(ButceYonetDbContext context, ReportConsistencySettings settings, DateTime now, CancellationToken ct)
    {
        // CreateTime/UpdateTime AuditInterceptor'da DateTime.Now ile yazılıyor. DbSet soft-delete filtrelemez; silinenler de dahil.
        var since = DateTime.Now - RecentWindow;
        var recent = await context.TransactionsV2
            .AsNoTracking()
            .Where(t => t.CreateTime >= since || t.UpdateTime >= since)
            .Select(t => t.NotebookV2.UserId)
            .Distinct()
            .ToListAsync(ct);

        var sliceCount = settings.SliceCount;
        var remainder = now.DayOfYear % sliceCount;
        var slice = await context.Set<NotebookV2>()
            .AsNoTracking()
            .Where(n => n.UserId % sliceCount == remainder)
            .Select(n => n.UserId)
            .Distinct()
            .ToListAsync(ct);

        return recent.Union(slice).OrderBy(id => id).ToList();
    }

    private async Task CleanupAsync(ButceYonetDbContext context, DateTime now, CancellationToken ct)
    {
        var cutoff = now.AddDays(-RetentionDays);
        var oldRunIds = await context.ReportConsistencyRuns
            .Where(r => r.StartedAt < cutoff)
            .Select(r => r.Id)
            .ToListAsync(ct);

        if (oldRunIds.Count == 0)
            return;

        // Operasyonel log: kalıcı silinir.
        await context.ReportConsistencyIssues.Where(i => oldRunIds.Contains(i.RunId)).ExecuteDeleteAsync(ct);
        await context.ReportConsistencyRuns.Where(r => oldRunIds.Contains(r.Id)).ExecuteDeleteAsync(ct);
        _logger.LogInformation("Report consistency: removed {Count} runs older than {Days} days.", oldRunIds.Count, RetentionDays);
    }
}
