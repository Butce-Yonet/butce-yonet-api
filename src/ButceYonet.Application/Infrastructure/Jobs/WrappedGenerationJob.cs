using System.Text.Json;
using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.Shared;
using ButceYonet.Application.Application.Wrapped;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Infrastructure.Configuration;
using ButceYonet.Application.Infrastructure.Data;
using DotBoil.EFCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ButceYonet.Application.Infrastructure.Jobs;

// Yıllık özet (Wrapped) üretimi. Bkz. docs/wrapped.md › WrappedGenerationJob.
//
// Saatte bir uyanır ve sadece 1 Ocak 03:00 - 1 Şubat (TR) penceresinde iş yapar:
//   Faz 1: YearInReview satırı olmayan (ya da eski Version'daki) kullanıcıların özetini üretir. (UserId, Year)
//          unique olduğu için çökme/yeniden deploy sonrası kaldığı yerden devam eder.
//   Faz 2: 11:00-21:00 arasında saatte en fazla NotificationsPerHour kullanıcı için YearInReviewReady sinyali yazar;
//          sinyaller mevcut EngagementSignalDispatchJob hattından push + mail olarak gider.
// Wrapped:ForceYear doluysa pencere atlanır, sadece Wrapped:UserIds üretilir (her turda yeniden), bildirim fazı çalışmaz.
public class WrappedGenerationJob : BackgroundService
{
    private const int BatchSize = 500;
    private const int GenerationStartHour = 3;
    private const int NotificationStartHour = 11;
    private const int NotificationEndHour = 21;
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private readonly ILogger<WrappedGenerationJob> _logger;
    private readonly IServiceProvider _serviceProvider;
    private readonly WrappedOptions _options;

    // Aynı saat içinde (ör. yeniden başlatma) ikinci bir bildirim dalgası yazılmasın.
    private DateTime? _lastWaveHour;

    public WrappedGenerationJob(ILogger<WrappedGenerationJob> logger, IServiceProvider serviceProvider, WrappedOptions options)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
        _options = options;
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
                _logger.LogInformation("Wrapped generation job cancelled.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Wrapped generation job failed.");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var now = AppTime.Now;
        var year = _options.ForceYear ?? now.Year - 1;

        if (_options.ForceYear is null)
        {
            var windowStart = new DateTime(now.Year, 1, 1, GenerationStartHour, 0, 0);
            var windowEnd = new DateTime(now.Year, 2, 1);
            if (now < windowStart || now >= windowEnd)
                return;
        }

        await GenerateMissingAsync(year, ct);

        if (_options.ForceYear is null && now.Hour is >= NotificationStartHour and < NotificationEndHour)
        {
            var hour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0);
            if (_lastWaveHour != hour)
            {
                await ReleaseNotificationWaveAsync(year, ct);
                _lastWaveHour = hour;
            }
        }
    }

    // Faz 1
    private async Task GenerateMissingAsync(int year, CancellationToken ct)
    {
        var startedAt = DateTime.UtcNow;
        int generated = 0, notEligible = 0, failed = 0;
        var lastUserId = 0;
        var forced = _options.ForceYear is not null;

        while (!ct.IsCancellationRequested)
        {
            await using var scope = _serviceProvider.CreateAsyncScope();
            var userRepository = scope.ServiceProvider.GetRequiredService<IRepository<User, ButceYonetAuthorizationDbContext>>();
            var reviewRepository = scope.ServiceProvider.GetRequiredService<IRepository<YearInReview, ButceYonetDbContext>>();
            var generator = scope.ServiceProvider.GetRequiredService<IWrappedGenerator>();

            var yearEnd = new DateTime(year + 1, 1, 1);
            var userQuery = userRepository.Get().Where(u => !u.IsPassive && u.Id > lastUserId && u.CreateTime < yearEnd);
            if (forced)
                userQuery = userQuery.Where(u => _options.UserIds.Contains(u.Id));

            var userIds = await userQuery.OrderBy(u => u.Id).Select(u => u.Id).Take(BatchSize).ToListAsync(ct);
            if (userIds.Count == 0)
                break;

            lastUserId = userIds[^1];

            var existing = await reviewRepository
                .Get()
                .Where(r => r.Year == year && userIds.Contains(r.UserId))
                .ToDictionaryAsync(r => r.UserId, ct);

            foreach (var userId in userIds)
            {
                existing.TryGetValue(userId, out var review);
                if (review is not null && review.Version >= WrappedVersion.Current && !forced)
                    continue;

                var isNew = review is null;
                review ??= new YearInReview { UserId = userId, Year = year };

                try
                {
                    await generator.ComputeAsync(review, ct);

                    if (isNew)
                        await reviewRepository.AddAsync(review);
                    else
                        reviewRepository.Update(review);

                    await reviewRepository.SaveChangesAsync();

                    if (review.IsEligible) generated++; else notEligible++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Tek kullanıcının hatası turu durdurmaz; satır yazılmadığı için sonraki turda tekrar denenir.
                    // DbUpdateException burada çoğunlukla başka bir instance'ın aynı satırı yazmış olmasıdır (unique index).
                    failed++;
                    _logger.LogError(ex, "Wrapped generation failed for user {UserId}, year {Year}.", userId, year);
                }
            }
        }

        if (generated + notEligible + failed > 0)
            _logger.LogInformation(
                "Wrapped {Year}: generated {Generated}, not eligible {NotEligible}, failed {Failed} in {Elapsed}.",
                year, generated, notEligible, failed, DateTime.UtcNow - startedAt);
    }

    // Faz 2
    private async Task ReleaseNotificationWaveAsync(int year, CancellationToken ct)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var reviewRepository = scope.ServiceProvider.GetRequiredService<IRepository<YearInReview, ButceYonetDbContext>>();
        var signalRepository = scope.ServiceProvider.GetRequiredService<IRepository<EngagementSignal, ButceYonetDbContext>>();

        var reviews = await reviewRepository
            .Get()
            .Where(r => r.Year == year && r.IsEligible && r.NotifiedAt == null)
            .OrderBy(r => r.Id)
            .Take(_options.NotificationsPerHour)
            .ToListAsync(ct);

        if (reviews.Count == 0)
            return;

        var now = DateTime.UtcNow;
        foreach (var review in reviews)
        {
            await signalRepository.AddAsync(new EngagementSignal
            {
                UserId = review.UserId,
                Type = EngagementSignalType.YearInReviewReady,
                OccurredAt = now,
                PayloadJson = JsonSerializer.Serialize(new YearInReviewReadySignalPayload { Year = year, Persona = review.Persona })
            });

            review.NotifiedAt = now;
            reviewRepository.Update(review);
        }

        // İki repository aynı scoped DbContext'i kullanır: sinyaller ve NotifiedAt tek SaveChanges ile atomik yazılır.
        await signalRepository.SaveChangesAsync();

        _logger.LogInformation("Wrapped {Year}: {Count} notification signals released.", year, reviews.Count);
    }
}
