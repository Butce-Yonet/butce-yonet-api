using System.Text.Json;
using ButceYonet.Application.Application.Features.FinancialHealth.GetFinancialHealth;
using ButceYonet.Application.Application.FinancialHealth;
using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.Shared;
using ButceYonet.Application.Application.Shared.Dtos;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Infrastructure.Configuration;
using ButceYonet.Application.Infrastructure.Data;
using ButceYonet.Application.Infrastructure.Services;
using DotBoil.Caching;
using DotBoil.Parameter;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ButceYonet.Application.Infrastructure.Jobs;

// Aylık finansal sağlık skoru. Bkz. docs/financial-health-score.md › 8.
//
// Saatte bir uyanır:
//   Faz 1 (üretim): ayın 1'i 06:00'dan 3'ü sonuna kadar (TR). Geçen ay işlemi olan ve o ay için kaydı olmayan
//          kullanıcılar 500'erli işlenir. Uygun olmayanlar için de InsufficientData yazılır. (UserId, Period) unique
//          olduğu için çökme/yeniden deploy sonrası kaldığı yerden devam eder. 06:00, 04:00'teki rapor tutarlılık
//          kontrolünden sonra çalışmak içindir.
//   Faz 2 (bildirim): 11:00-21:00 arası saatte en fazla NotificationsPerHour Scored kayıt için sinyal. Ayın 1'i-3'ü;
//          Ocak'ta Wrapped bildirimleriyle çakışmasın diye 2'si-4'ü.
// ForceUserIds doluysa pencere atlanır, sadece o kullanıcılar ForcePeriod (yoksa geçen ay) için her turda yeniden
// hesaplanır, bildirim fazı çalışmaz.
public class FinancialHealthScoreJob : BackgroundService
{
    private const int BatchSize = 500;
    private const int GenerationStartHour = 6;
    private const int GenerationLastDay = 3;
    private const int NotificationStartHour = 11;
    private const int NotificationEndHour = 21;
    private const int NotificationDays = 3;
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private readonly ILogger<FinancialHealthScoreJob> _logger;
    private readonly IServiceProvider _serviceProvider;

    // Aynı saat içinde (ör. yeniden başlatma) ikinci bir bildirim dalgası yazılmasın.
    private DateTime? _lastWaveHour;

    public FinancialHealthScoreJob(ILogger<FinancialHealthScoreJob> logger, IServiceProvider serviceProvider)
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
                _logger.LogInformation("Financial health score job cancelled.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Financial health score job failed.");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        FinancialHealthSettings settings;
        using (var scope = _serviceProvider.CreateScope())
            settings = await FinancialHealthSettings.LoadAsync(scope.ServiceProvider.GetRequiredService<IParameterManager>());

        if (!settings.IsActive)
            return;

        var now = AppTime.Now;
        var lastMonth = new DateTime(now.Year, now.Month, 1).AddMonths(-1);

        if (settings.ForceUserIds.Count > 0)
        {
            await GenerateAsync(settings.ForcePeriod ?? lastMonth, settings.ForceUserIds, ct);
            return;
        }

        if (IsGenerationWindow(now))
            await GenerateAsync(lastMonth, forcedUserIds: null, ct);

        if (settings.NotificationsEnabled && IsNotificationWindow(now))
        {
            var hour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0);
            if (_lastWaveHour != hour)
            {
                await ReleaseNotificationWaveAsync(lastMonth, settings.NotificationsPerHour, ct);
                _lastWaveHour = hour;
            }
        }
    }

    public static bool IsGenerationWindow(DateTime now) =>
        now.Day <= GenerationLastDay && (now.Day > 1 || now.Hour >= GenerationStartHour);

    public static bool IsNotificationWindow(DateTime now)
    {
        var firstDay = now.Month == 1 ? 2 : 1;
        return now.Day >= firstDay && now.Day < firstDay + NotificationDays &&
               now.Hour is >= NotificationStartHour and < NotificationEndHour;
    }

    // Faz 1
    private async Task GenerateAsync(DateTime period, IReadOnlyList<int>? forcedUserIds, CancellationToken ct)
    {
        var startedAt = DateTime.UtcNow;
        int scored = 0, insufficient = 0, failed = 0;
        var lastUserId = 0;
        var forced = forcedUserIds is not null;
        var nextMonth = period.AddMonths(1);

        while (!ct.IsCancellationRequested)
        {
            await using var scope = _serviceProvider.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<ButceYonetDbContext>();
            var service = scope.ServiceProvider.GetRequiredService<IFinancialHealthScoreService>();
            var cache = scope.ServiceProvider.GetRequiredService<ICache>();

            List<int> userIds;
            if (forced)
            {
                userIds = forcedUserIds!.Where(id => id > lastUserId).OrderBy(id => id).Take(BatchSize).ToList();
            }
            else
            {
                // Geçen ay en az bir işlemi olan kullanıcılar.
                userIds = await context.TransactionsV2
                    .AsNoTracking()
                    .Where(t => !t.IsDeleted && t.TransactionDate >= period && t.TransactionDate < nextMonth && t.NotebookV2.UserId > lastUserId)
                    .Select(t => t.NotebookV2.UserId)
                    .Distinct()
                    .OrderBy(id => id)
                    .Take(BatchSize)
                    .ToListAsync(ct);
            }

            if (userIds.Count == 0)
                break;

            lastUserId = userIds[^1];

            var existing = await context.FinancialHealthScores
                .Where(s => s.Period == period && userIds.Contains(s.UserId))
                .ToDictionaryAsync(s => s.UserId, ct);

            foreach (var userId in userIds)
            {
                existing.TryGetValue(userId, out var score);
                // Normal turda mevcut kayıt yeniden hesaplanmaz (hedef bakiyesi o anki değerle dondurulur).
                if (score is not null && !forced)
                    continue;

                var isNew = score is null;
                score ??= new FinancialHealthScore { UserId = userId, Period = period };

                try
                {
                    await service.ComputeAsync(score, ct);

                    if (isNew)
                        context.FinancialHealthScores.Add(score);
                    else
                        context.FinancialHealthScores.Update(score);

                    await context.SaveChangesAsync(ct);

                    await cache.RemoveAsync(GetFinancialHealthQueryHandler.CacheKey(null, userId));
                    await cache.RemoveAsync(GetFinancialHealthQueryHandler.CacheKey(period.ToString("yyyy-MM"), userId));

                    if (score.Status == FinancialHealthStatus.Scored) scored++; else insufficient++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Tek kullanıcının hatası turu durdurmaz; satır yazılmadığı için sonraki turda tekrar denenir.
                    // DbUpdateException burada çoğunlukla başka bir instance'ın aynı satırı yazmış olmasıdır (unique index).
                    failed++;
                    _logger.LogError(ex, "Financial health score failed for user {UserId}, period {Period:yyyy-MM}.", userId, period);
                }
                finally
                {
                    context.ChangeTracker.Clear();
                }
            }
        }

        if (scored + insufficient + failed > 0)
            _logger.LogInformation(
                "Financial health {Period:yyyy-MM}: scored {Scored}, insufficient data {Insufficient}, failed {Failed} in {Elapsed}{Forced}.",
                period, scored, insufficient, failed, DateTime.UtcNow - startedAt, forced ? " (forced)" : "");
    }

    // Faz 2
    private async Task ReleaseNotificationWaveAsync(DateTime period, int limit, CancellationToken ct)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ButceYonetDbContext>();

        var scores = await context.FinancialHealthScores
            .Where(s => !s.IsDeleted && s.Period == period && s.Status == FinancialHealthStatus.Scored && s.NotifiedAt == null)
            .OrderBy(s => s.Id)
            .Take(limit)
            .AsTracking()
            .ToListAsync(ct);

        if (scores.Count == 0)
            return;

        var previousPeriod = period.AddMonths(-1);
        var userIds = scores.Select(s => s.UserId).ToList();
        var previous = await context.FinancialHealthScores
            .AsNoTracking()
            .Where(s => !s.IsDeleted && s.Period == previousPeriod && s.Status == FinancialHealthStatus.Scored && userIds.Contains(s.UserId))
            .ToDictionaryAsync(s => s.UserId, ct);

        var now = DateTime.UtcNow;
        foreach (var score in scores)
        {
            previous.TryGetValue(score.UserId, out var prev);
            var topMover = prev is null
                ? null
                : FinancialHealthTrend.TopMover(Components(score.ComponentsJson), Components(prev.ComponentsJson));

            context.Set<EngagementSignal>().Add(new EngagementSignal
            {
                UserId = score.UserId,
                Type = EngagementSignalType.FinancialHealthScoreReady,
                OccurredAt = now,
                PayloadJson = JsonSerializer.Serialize(new FinancialHealthSignalPayload
                {
                    Period = period,
                    Score = score.Score!.Value,
                    ScoreChange = prev is null ? null : score.Score - prev.Score,
                    TopMoverCode = topMover?.Code
                })
            });

            score.NotifiedAt = now;
        }

        // Sinyaller ve NotifiedAt tek SaveChanges ile atomik yazılır.
        await context.SaveChangesAsync(ct);

        _logger.LogInformation("Financial health {Period:yyyy-MM}: {Count} notification signals released.", period, scores.Count);
    }

    private static List<FinancialHealthComponentDto> Components(string json) =>
        JsonSerializer.Deserialize<List<FinancialHealthComponentDto>>(json, FinancialHealthScoreService.JsonOptions) ?? new();
}
