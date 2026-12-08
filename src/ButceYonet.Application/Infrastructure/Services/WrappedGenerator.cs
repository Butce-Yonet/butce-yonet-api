using System.Text.Json;
using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.Wrapped;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Infrastructure.Configuration;
using ButceYonet.Application.Infrastructure.Data;
using DotBoil.EFCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ButceYonet.Application.Infrastructure.Services;

/// <summary>
/// Bir kullanıcının bir yıllık verisini tek seferde yükler, uygunluğu ve ana para birimini belirler, kartları sırayla
/// hesaplar. Bir kart hata verirse sadece o kart düşer, özet yine üretilir. Bkz. docs/wrapped.md › Kart hesaplama.
/// </summary>
public class WrappedGenerator : IWrappedGenerator
{
    public static readonly JsonSerializerOptions PayloadJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IRepository<NotebookV2, ButceYonetDbContext> _notebookRepository;
    private readonly IRepository<TransactionV2, ButceYonetDbContext> _transactionRepository;
    private readonly IRepository<NonCategorizedTransactionReport, ButceYonetDbContext> _nonCategorizedRepository;
    private readonly IRepository<CategorizedTransactionReportV2, ButceYonetDbContext> _categorizedRepository;
    private readonly IRepository<Goal, ButceYonetDbContext> _goalRepository;
    private readonly IRepository<Budget, ButceYonetDbContext> _budgetRepository;
    private readonly IRepository<Subscription, ButceYonetDbContext> _subscriptionRepository;
    private readonly IRepository<Currency, ButceYonetDbContext> _currencyRepository;
    private readonly IBudgetSpendingCalculator _budgetSpendingCalculator;
    private readonly IEnumerable<IWrappedCardCalculator> _calculators;
    private readonly WrappedOptions _options;
    private readonly ILogger<WrappedGenerator> _logger;

    public WrappedGenerator(
        IRepository<NotebookV2, ButceYonetDbContext> notebookRepository,
        IRepository<TransactionV2, ButceYonetDbContext> transactionRepository,
        IRepository<NonCategorizedTransactionReport, ButceYonetDbContext> nonCategorizedRepository,
        IRepository<CategorizedTransactionReportV2, ButceYonetDbContext> categorizedRepository,
        IRepository<Goal, ButceYonetDbContext> goalRepository,
        IRepository<Budget, ButceYonetDbContext> budgetRepository,
        IRepository<Subscription, ButceYonetDbContext> subscriptionRepository,
        IRepository<Currency, ButceYonetDbContext> currencyRepository,
        IBudgetSpendingCalculator budgetSpendingCalculator,
        IEnumerable<IWrappedCardCalculator> calculators,
        WrappedOptions options,
        ILogger<WrappedGenerator> logger)
    {
        _notebookRepository = notebookRepository;
        _transactionRepository = transactionRepository;
        _nonCategorizedRepository = nonCategorizedRepository;
        _categorizedRepository = categorizedRepository;
        _goalRepository = goalRepository;
        _budgetRepository = budgetRepository;
        _subscriptionRepository = subscriptionRepository;
        _currencyRepository = currencyRepository;
        _budgetSpendingCalculator = budgetSpendingCalculator;
        _calculators = calculators;
        _options = options;
        _logger = logger;
    }

    public async Task ComputeAsync(YearInReview target, CancellationToken cancellationToken = default)
    {
        var userId = target.UserId;
        var year = target.Year;

        // "2026" = yerel saatle [2026-01-01 00:00, 2027-01-01 00:00). Tarihler yerel saatle saklanıyor (AppTime).
        var rangeStart = new DateTime(year, 1, 1);
        var rangeEnd = rangeStart.AddYears(1);

        var notebookIds = await _notebookRepository
            .Get()
            .Where(n => n.UserId == userId)
            .Select(n => n.Id)
            .ToListAsync(cancellationToken);

        var transactions = await _transactionRepository
            .Get()
            .Where(t => notebookIds.Contains(t.NotebookV2Id) && t.TransactionDate >= rangeStart && t.TransactionDate < rangeEnd)
            .Select(t => new WrappedTransaction(t.Id, t.Name, t.Amount, t.CurrencyId, t.TransactionType, t.TransactionDate, t.CreateTime, t.GoalId))
            .ToListAsync(cancellationToken);

        target.Version = WrappedVersion.Current;
        target.GeneratedAt = DateTime.UtcNow;

        var activeMonths = transactions.Select(t => t.TransactionDate.Month).Distinct().Count();
        if (transactions.Count < _options.MinTransactions || activeMonths < _options.MinActiveMonths)
        {
            target.IsEligible = false;
            target.CurrencyId = null;
            target.Persona = null;
            target.PayloadJson = "[]";
            return;
        }

        // Ana para birimi: yıl içinde en çok işlem yapılan. Kur çevirisi yapılmaz.
        var currencyId = transactions
            .GroupBy(t => t.CurrencyId)
            .OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Sum(t => t.Amount))
            .ThenBy(g => g.Key)
            .First().Key;

        var data = new WrappedData
        {
            Transactions = transactions,
            NonCategorized = await _nonCategorizedRepository
                .Get()
                .Where(r => notebookIds.Contains(r.NotebookV2Id) && r.Term >= rangeStart && r.Term < rangeEnd)
                .Select(r => new WrappedReportRow(r.CurrencyId, r.TransactionType, r.Term, r.Amount))
                .ToListAsync(cancellationToken),
            Categorized = await _categorizedRepository
                .Get()
                .Where(r => notebookIds.Contains(r.NotebookV2Id) && r.Term >= rangeStart && r.Term < rangeEnd)
                .Select(r => new WrappedLabelReportRow(r.UserLabelId, r.UserLabel.Name, r.CurrencyId, r.TransactionType, r.Term, r.Amount))
                .ToListAsync(cancellationToken),
            Goals = await _goalRepository.Get().Where(g => g.UserId == userId).ToListAsync(cancellationToken),
            Budgets = await _budgetRepository.Get().Where(b => b.UserId == userId).ToListAsync(cancellationToken),
            BudgetSpending = await _budgetSpendingCalculator.LoadAsync(userId, rangeStart, rangeEnd.AddDays(-1), cancellationToken),
            Subscriptions = await _subscriptionRepository.Get().Where(s => s.UserId == userId).ToListAsync(cancellationToken),
            Currencies = await _currencyRepository.GetAll().ToDictionaryAsync(c => c.Id, cancellationToken)
        };

        var context = new WrappedContext
        {
            UserId = userId,
            Year = year,
            CurrencyId = currencyId,
            RangeStart = rangeStart,
            RangeEnd = rangeEnd,
            NotebookIds = notebookIds,
            Data = data,
            Options = _options
        };

        foreach (var calculator in _calculators.OrderBy(c => c.Order))
        {
            try
            {
                var card = await calculator.CalculateAsync(context, cancellationToken);
                if (card is not null)
                    context.Cards.Add(card);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Wrapped card {CardType} failed for user {UserId}, year {Year}. Card skipped.", calculator.Type, userId, year);
            }
        }

        target.IsEligible = true;
        target.CurrencyId = currencyId;
        target.Persona = context.Card<PersonaCardData>(WrappedCardTypes.Persona)?.Code ?? WrappedPersonas.Balanced;
        target.PayloadJson = JsonSerializer.Serialize(context.Cards, PayloadJsonOptions);
    }
}
