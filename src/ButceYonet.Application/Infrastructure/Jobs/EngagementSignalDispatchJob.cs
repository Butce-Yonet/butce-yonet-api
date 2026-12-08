using System.Globalization;
using System.Text.Json;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Infrastructure.Data;
using ButceYonet.Application.Infrastructure.MailTemplates;
using ButceYonet.Application.Infrastructure.Notifications;
using DotBoil.EFCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ButceYonet.Application.Infrastructure.Jobs;

// Faz II: EngagementSignalJob ve TransactionCreatedDomainEventConsumer'ın ürettiği sinyalleri
// (IsSent = false) kullanıcının dilinde push notification ve mail olarak gönderir.
// Her kanal kullanıcının kendi tercihine (MobileNotification / Email) göre ayrı ayrı gönderilir.
//
// Bir sinyal "işlendi" sayılıp IsSent = true / SentAt = now olarak işaretlenir. Bu şu durumları kapsar:
//   - en az bir kanaldan gönderildi,
//   - hiçbir kanal hata vermedi (ör. iki kanal da kapalı ya da kayıtlı cihaz yok),
//   - sinyal MaxSignalAge'den eski (örn. ilk deploy'da biriken eski sinyaller "dün 7 günlük seri" gibi
//     bayat bildirimler olarak gitmesin).
// Hiçbir kanaldan gönderilemediyse ve en az biri exception fırlattıysa sinyal işaretlenmez, bir sonraki turda
// tekrar denenir. Bir kanal gönderip diğeri hata verdiyse tekrar denenmez: aksi halde başarılı kanal
// (ör. push) her turda aynı bildirimi tekrar gönderirdi. Kanal bazlı durum tutulmadığı için bu bilinçli bir
// tercihtir; hata veren kanal loglanır.
public class EngagementSignalDispatchJob : BackgroundService
{
    private const int BatchSize = 200;
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MaxSignalAge = TimeSpan.FromHours(48);

    private readonly ILogger<EngagementSignalDispatchJob> _logger;
    private readonly IServiceProvider _serviceProvider;

    public EngagementSignalDispatchJob(
        ILogger<EngagementSignalDispatchJob> logger,
        IServiceProvider serviceProvider)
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
                _logger.LogInformation("Engagement signal dispatch job timed out.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Engagement signal dispatch job failed.");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateAsyncScope();
        var signalRepository = scope.ServiceProvider.GetRequiredService<IRepository<EngagementSignal, ButceYonetDbContext>>();
        var currencyRepository = scope.ServiceProvider.GetRequiredService<IRepository<Currency, ButceYonetDbContext>>();
        var recipientProvider = scope.ServiceProvider.GetRequiredService<INotificationRecipientProvider>();
        var pushSender = scope.ServiceProvider.GetRequiredService<IPushNotificationSender>();
        var mailSender = scope.ServiceProvider.GetRequiredService<IMailNotificationSender>();

        var signals = await signalRepository
            .GetAll()
            .Where(s => !s.IsSent)
            .OrderBy(s => s.OccurredAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        if (signals.Count == 0)
            return;

        var currencyMap = await currencyRepository.GetAll().ToDictionaryAsync(c => c.Id, cancellationToken);
        var recipients = await recipientProvider.GetManyAsync(signals.Select(s => s.UserId), cancellationToken);
        var staleThreshold = DateTime.UtcNow - MaxSignalAge;
        var processedIds = new List<int>();

        foreach (var signal in signals)
        {
            if (signal.OccurredAt < staleThreshold || !recipients.TryGetValue(signal.UserId, out var recipient))
            {
                processedIds.Add(signal.Id);
                continue;
            }

            object[] args;
            string key;
            try
            {
                args = BuildArgs(signal, recipient.Culture, currencyMap);
                key = BuildKey(signal);
            }
            catch (JsonException ex)
            {
                // Bozuk payload tekrar denenince düzelmez; işaretleyip geç.
                _logger.LogWarning(ex, "Engagement signal {SignalId} has an invalid payload, skipping.", signal.Id);
                processedIds.Add(signal.Id);
                continue;
            }

            var pushResult = await SendPushAsync(pushSender, recipient, signal, key, args, cancellationToken);
            var mailResult = await SendMailAsync(mailSender, recipient, signal, key, args, cancellationToken);

            var anySent = pushResult == DeliveryResult.Sent || mailResult == DeliveryResult.Sent;
            var anyFailed = pushResult == DeliveryResult.Failed || mailResult == DeliveryResult.Failed;

            if (anySent || !anyFailed)
                processedIds.Add(signal.Id);
            else
                _logger.LogWarning("Engagement signal {SignalId} could not be sent on any channel, will retry.", signal.Id);
        }

        if (processedIds.Count == 0)
            return;

        var now = DateTime.UtcNow;
        await signalRepository
            .GetAll()
            .Where(s => processedIds.Contains(s.Id))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.IsSent, true)
                .SetProperty(s => s.SentAt, now), cancellationToken);
    }

    private async Task<DeliveryResult> SendPushAsync(
        IPushNotificationSender pushSender,
        NotificationRecipient recipient,
        EngagementSignal signal,
        string key,
        object[] args,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await pushSender.SendAsync(
                recipient,
                $"{key}.Title",
                $"{key}.Body",
                args,
                BuildData(signal),
                cancellationToken);

            return result is null ? DeliveryResult.Skipped : DeliveryResult.Sent;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Engagement signal {SignalId} push could not be sent.", signal.Id);
            return DeliveryResult.Failed;
        }
    }

    private async Task<DeliveryResult> SendMailAsync(
        IMailNotificationSender mailSender,
        NotificationRecipient recipient,
        EngagementSignal signal,
        string key,
        object[] args,
        CancellationToken cancellationToken)
    {
        try
        {
            var model = new EngagementSignalTemplateModel
            {
                UserName = recipient.DisplayName,
                Key = key,
                Args = args
            };

            var sent = await mailSender.SendAsync(
                recipient,
                "EngagementSignalTemplate",
                $"{key}.Subject",
                model,
                cancellationToken: cancellationToken);

            return sent ? DeliveryResult.Sent : DeliveryResult.Skipped;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Engagement signal {SignalId} mail could not be sent.", signal.Id);
            return DeliveryResult.Failed;
        }
    }

    private enum DeliveryResult
    {
        Skipped,
        Sent,
        Failed
    }

    // Localizations'taki "EngagementSignal.{Type}.Title/Body" metinleri (Notification ve Mail grupları) bu sırayla {0}, {1}, {2} alır.
    private static object[] BuildArgs(EngagementSignal signal, CultureInfo culture, Dictionary<int, Currency> currencyMap)
    {
        switch (signal.Type)
        {
            case EngagementSignalType.GoalProgressMilestone:
            case EngagementSignalType.GoalCompleted:
            {
                var payload = Deserialize<GoalProgressSignalPayload>(signal);
                return new object[] { payload.GoalName, payload.Percentage };
            }
            case EngagementSignalType.GoalDeadlineApproaching:
            {
                var payload = Deserialize<GoalDeadlineApproachingSignalPayload>(signal);
                return new object[]
                {
                    payload.GoalName,
                    payload.DaysRemaining,
                    FormatAmount(payload.RemainingAmount, payload.CurrencyId, culture, currencyMap)
                };
            }
            case EngagementSignalType.StreakMilestone:
            {
                var payload = Deserialize<StreakMilestoneSignalPayload>(signal);
                return new object[] { payload.StreakDays };
            }
            case EngagementSignalType.InactivityWarning:
            {
                var payload = Deserialize<InactivityWarningSignalPayload>(signal);
                return new object[] { payload.DaysSinceLastTransaction };
            }
            case EngagementSignalType.AnomalousSpending:
            {
                var payload = Deserialize<AnomalousSpendingSignalPayload>(signal);
                return new object[]
                {
                    payload.TransactionName,
                    FormatAmount(payload.Amount, payload.CurrencyId, culture, currencyMap),
                    payload.Ratio.ToString("0.#", culture)
                };
            }
            case EngagementSignalType.BudgetThresholdReached:
            case EngagementSignalType.BudgetExceeded:
            {
                // Genel bütçe metinlerinde {0} kullanılmaz (bkz. BuildKey), sıra korunsun diye boş geçilir.
                var payload = Deserialize<BudgetSignalPayload>(signal);
                return new object[]
                {
                    payload.LabelName ?? string.Empty,
                    payload.Percentage,
                    FormatAmount(payload.SpentAmount, payload.CurrencyId, culture, currencyMap),
                    FormatAmount(payload.BudgetAmount, payload.CurrencyId, culture, currencyMap)
                };
            }
            case EngagementSignalType.YearInReviewReady:
            {
                var payload = Deserialize<YearInReviewReadySignalPayload>(signal);
                return new object[] { payload.Year };
            }
            case EngagementSignalType.FinancialHealthScoreReady:
            {
                // {0} lokalize ay adı, {1} skor, {2} değişim metni ("+10 puan" / "−4 puan" / "değişmedi").
                var payload = Deserialize<FinancialHealthSignalPayload>(signal);
                return new object[]
                {
                    culture.TextInfo.ToTitleCase(culture.DateTimeFormat.GetMonthName(payload.Period.Month)),
                    payload.Score,
                    FormatScoreChange(payload.ScoreChange, culture)
                };
            }
            default:
                return Array.Empty<object>();
        }
    }

    // Localizations'taki anahtar öneki. Genel (etiketsiz) bütçe sinyalleri etiket adı içermeyen
    // ayrı metinlere ("...General") gider.
    private static string BuildKey(EngagementSignal signal)
    {
        var key = $"EngagementSignal.{signal.Type}";

        if (signal.Type is EngagementSignalType.BudgetThresholdReached or EngagementSignalType.BudgetExceeded &&
            Deserialize<BudgetSignalPayload>(signal).LabelName is null)
            return $"{key}General";

        // İlk skor (önceki ay yok) değişim içermeyen ayrı metne gider.
        if (signal.Type == EngagementSignalType.FinancialHealthScoreReady &&
            Deserialize<FinancialHealthSignalPayload>(signal).ScoreChange is null)
            return $"{key}First";

        return key;
    }

    // Mobil uygulamanın bildirime tıklanınca ilgili ekrana gidebilmesi için.
    private static Dictionary<string, string> BuildData(EngagementSignal signal)
    {
        var data = new Dictionary<string, string>
        {
            ["type"] = signal.Type.ToString(),
            ["signalId"] = signal.Id.ToString()
        };

        if (signal.GoalId.HasValue)
            data["goalId"] = signal.GoalId.Value.ToString();

        if (signal.TransactionId.HasValue)
            data["transactionId"] = signal.TransactionId.Value.ToString();

        if (signal.BudgetId.HasValue)
            data["budgetId"] = signal.BudgetId.Value.ToString();

        // Wrapped bildirimi: istemci data.year ile ilgili yılın özetini açar (deep link: wrapped/{year}).
        if (signal.Type == EngagementSignalType.YearInReviewReady)
            data["year"] = Deserialize<YearInReviewReadySignalPayload>(signal).Year.ToString();

        // Finansal sağlık skoru: istemci data.period ile ilgili ayın skorunu açar (financial-health?period=YYYY-MM).
        if (signal.Type == EngagementSignalType.FinancialHealthScoreReady)
            data["period"] = Deserialize<FinancialHealthSignalPayload>(signal).Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        return data;
    }

    private static string FormatScoreChange(int? change, CultureInfo culture)
    {
        var turkish = culture.TwoLetterISOLanguageName == "tr";
        return change switch
        {
            null or 0 => turkish ? "değişmedi" : "no change",
            > 0 => turkish ? $"+{change} puan" : $"+{change} points",
            _ => turkish ? $"\u2212{-change} puan" : $"\u2212{-change} points"
        };
    }

    private static T Deserialize<T>(EngagementSignal signal)
    {
        return JsonSerializer.Deserialize<T>(signal.PayloadJson)
               ?? throw new JsonException($"Payload of signal {signal.Id} is empty.");
    }

    private static string FormatAmount(decimal amount, int currencyId, CultureInfo culture, Dictionary<int, Currency> currencyMap)
    {
        var formatted = amount.ToString("N2", culture);
        var currency = currencyMap.GetValueOrDefault(currencyId);

        if (currency is null)
            return formatted;

        return currency.IsSymbolRight ? $"{formatted} {currency.Symbol}" : $"{currency.Symbol} {formatted}";
    }
}
