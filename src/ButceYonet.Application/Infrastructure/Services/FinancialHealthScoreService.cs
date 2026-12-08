using System.Text.Json;
using ButceYonet.Application.Application.FinancialHealth;
using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.Shared;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ButceYonet.Application.Infrastructure.Services;

/// <summary>Finansal sağlık skoru girdilerini yükler ve hesaplar. Bkz. docs/financial-health-score.md › 7.</summary>
public class FinancialHealthScoreService : IFinancialHealthScoreService
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private const int WindowMonths = 3;

    private readonly ButceYonetDbContext _context;
    private readonly IBudgetSpendingCalculator _spendingCalculator;

    public FinancialHealthScoreService(ButceYonetDbContext context, IBudgetSpendingCalculator spendingCalculator)
    {
        _context = context;
        _spendingCalculator = spendingCalculator;
    }

    public async Task ComputeAsync(FinancialHealthScore score, CancellationToken cancellationToken = default)
    {
        var input = await LoadInputAsync(score.UserId, score.Period, cancellationToken);
        var result = FinancialHealthCalculator.Calculate(input);

        score.Period = input.Period;
        score.CurrencyId = input.CurrencyId;
        score.Status = result.IsScored ? FinancialHealthStatus.Scored : FinancialHealthStatus.InsufficientData;
        score.Score = result.Score;
        score.Band = result.Band;
        score.ComponentsJson = JsonSerializer.Serialize(result.Components, JsonOptions);
        score.ActionsJson = JsonSerializer.Serialize(result.Actions, JsonOptions);
        score.CalculationVersion = FinancialHealthCalculator.CalculationVersion;
        score.CalculatedAt = DateTime.UtcNow;
    }

    public async Task<FinancialHealthInput> LoadInputAsync(int userId, DateTime period, CancellationToken cancellationToken = default)
    {
        var periodStart = new DateTime(period.Year, period.Month, 1);
        var nextMonth = periodStart.AddMonths(1);
        var periodEnd = nextMonth.AddDays(-1);
        var windowStart = periodStart.AddMonths(-(WindowMonths - 1));

        var transactions = _context.TransactionsV2
            .AsNoTracking()
            .Where(t => !t.IsDeleted && t.NotebookV2.UserId == userId);

        // Ana para birimi: pencerede en çok işlemi olan (eşitlikte küçük id). Kur çevirisi yok.
        var currencyId = await transactions
            .Where(t => t.TransactionDate >= windowStart && t.TransactionDate < nextMonth)
            .GroupBy(t => t.CurrencyId)
            .Select(g => new { CurrencyId = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.CurrencyId)
            .Select(x => (int?)x.CurrencyId)
            .FirstOrDefaultAsync(cancellationToken);

        // Uygunluk ve takip düzeni: biten ayın işlemleri, tüm para birimleri.
        var periodStats = await transactions
            .Where(t => t.TransactionDate >= periodStart && t.TransactionDate < nextMonth)
            .GroupBy(t => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Expenses = g.Count(t => t.TransactionType == TransactionTypes.Expense),
                Unlabeled = g.Count(t => t.TransactionType == TransactionTypes.Expense && !t.IsMatched)
            })
            .FirstOrDefaultAsync(cancellationToken);

        // İşlem girilen gün: kaydın oluşturulduğu gün (TransactionDate değil). Kaynak (manuel/otomatik) alanı olmadığı için hepsi sayılır.
        var createTimes = await transactions
            .Where(t => t.CreateTime >= periodStart && t.CreateTime < nextMonth)
            .Select(t => t.CreateTime)
            .ToListAsync(cancellationToken);

        var input = new FinancialHealthInput
        {
            Period = periodStart,
            CurrencyId = currencyId,
            TransactionCount = periodStats?.Total ?? 0,
            ExpenseCount = periodStats?.Expenses ?? 0,
            UnlabeledExpenseCount = periodStats?.Unlabeled ?? 0,
            ActiveDays = createTimes.Select(t => t.Date).Distinct().Count()
        };

        if (currencyId is null)
            return input;

        var cur = currencyId.Value;

        // Gelir / gider: rapor tablosu (etiketsiz işlemler dahil değil; bkz. bölüm 4).
        var reportRows = await _context.NonCategorizedTransactionReports
            .AsNoTracking()
            .Where(r => !r.IsDeleted &&
                        r.NotebookV2.UserId == userId &&
                        r.CurrencyId == cur &&
                        r.Term >= windowStart && r.Term < nextMonth &&
                        (r.TransactionType == TransactionTypes.Income || r.TransactionType == TransactionTypes.Expense))
            .Select(r => new { r.Term, r.TransactionType, r.Amount })
            .ToListAsync(cancellationToken);

        var months = Enumerable.Range(0, WindowMonths)
            .Select(i => windowStart.AddMonths(i))
            .Select(month =>
            {
                var rows = reportRows.Where(r => r.Term >= month && r.Term < month.AddMonths(1)).ToList();
                return new FinancialHealthMonth(
                    month,
                    rows.Where(r => r.TransactionType == TransactionTypes.Income).Sum(r => r.Amount),
                    rows.Where(r => r.TransactionType == TransactionTypes.Expense).Sum(r => r.Amount));
            })
            .ToList();

        var goalSavings = await _context.Set<Goal>()
            .AsNoTracking()
            .Where(g => !g.IsDeleted && g.UserId == userId && g.CurrencyId == cur)
            .SumAsync(g => (decimal?)g.CurrentAmount, cancellationToken) ?? 0m;

        return new FinancialHealthInput
        {
            Period = input.Period,
            CurrencyId = input.CurrencyId,
            TransactionCount = input.TransactionCount,
            ExpenseCount = input.ExpenseCount,
            UnlabeledExpenseCount = input.UnlabeledExpenseCount,
            ActiveDays = input.ActiveDays,
            Months = months,
            GoalSavings = goalSavings,
            BudgetPercentages = await LoadBudgetPercentagesAsync(userId, cur, periodEnd, cancellationToken)
        };
    }

    /// <summary>
    /// Ana para birimindeki her bütçe için period sonuna kadar <b>biten</b> son dönemin kullanım yüzdesi.
    /// Harcama bütçe ekranıyla aynı hesaplayıcıdan gelir; yüzdeler birebir aynıdır.
    /// </summary>
    private async Task<List<decimal>> LoadBudgetPercentagesAsync(int userId, int currencyId, DateTime periodEnd, CancellationToken cancellationToken)
    {
        var budgets = await _context.Set<Budget>()
            .AsNoTracking()
            .Where(b => !b.IsDeleted && b.UserId == userId && b.CurrencyId == currencyId)
            .ToListAsync(cancellationToken);

        var evaluated = budgets
            .Select(b => (Budget: b, Period: LastCompletedPeriod(b.PeriodStartDay, periodEnd)))
            // Dönem bittikten sonra oluşturulan bütçe o dönem için değerlendirilmez.
            .Where(x => x.Budget.CreateTime.Date <= x.Period.End)
            .ToList();

        if (evaluated.Count == 0)
            return new List<decimal>();

        var snapshot = await _spendingCalculator.LoadAsync(userId, evaluated.Min(x => x.Period.Start), periodEnd, cancellationToken);

        return evaluated
            .Select(x => BudgetProgressCalculator.GetPercentage(snapshot.GetSpent(x.Budget, x.Period.Start, x.Period.End), x.Budget.Amount))
            .ToList();
    }

    /// <summary>periodEnd'e kadar tamamlanmış son bütçe dönemi. Örn. ayın 15'inde başlayan bütçe, Ekim için 15 Eyl - 14 Eki.</summary>
    public static (DateTime Start, DateTime End) LastCompletedPeriod(int startDay, DateTime periodEnd)
    {
        var (start, end) = BudgetPeriodCalculator.GetPeriod(startDay, periodEnd);
        if (end.Date <= periodEnd.Date)
            return (start, end);

        var previousStart = start.AddMonths(-1);
        return (previousStart, previousStart.AddMonths(1).AddDays(-1));
    }
}
