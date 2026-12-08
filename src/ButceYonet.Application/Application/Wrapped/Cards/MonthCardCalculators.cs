using ButceYonet.Application.Domain.Enums;

namespace ButceYonet.Application.Application.Wrapped.Cards;

internal static class MonthlyExpense
{
    /// <summary>Ana para birimindeki aylık gider; sadece gideri olan (aktif) aylar.</summary>
    public static List<(int Month, decimal Amount)> Active(WrappedContext ctx) =>
        ctx.Data.NonCategorized
            .Where(r => r.CurrencyId == ctx.CurrencyId && r.TransactionType == TransactionTypes.Expense)
            .GroupBy(r => r.Term.Month)
            .Select(g => (Month: g.Key, Amount: g.Sum(r => r.Amount)))
            .Where(x => x.Amount > 0)
            .ToList();
}

public class PeakMonthCardCalculator : IWrappedCardCalculator
{
    public string Type => WrappedCardTypes.PeakMonth;
    public int Order => 4;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var months = MonthlyExpense.Active(ctx);
        if (months.Count == 0)
            return Task.FromResult<WrappedCard?>(null);

        var peak = months.OrderByDescending(m => m.Amount).ThenBy(m => m.Month).First();
        return Task.FromResult<WrappedCard?>(new WrappedCard(Type, new MonthCardData(peak.Month, WrappedContext.Round(peak.Amount))));
    }
}

public class LowestMonthCardCalculator : IWrappedCardCalculator
{
    public string Type => WrappedCardTypes.LowestMonth;
    public int Order => 5;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var months = MonthlyExpense.Active(ctx);

        // Tek aktif ayda en yüksek ve en düşük aynı ay olur; anlamsız.
        if (months.Count < 2)
            return Task.FromResult<WrappedCard?>(null);

        var lowest = months.OrderBy(m => m.Amount).ThenBy(m => m.Month).First();
        return Task.FromResult<WrappedCard?>(new WrappedCard(Type, new MonthCardData(lowest.Month, WrappedContext.Round(lowest.Amount))));
    }
}
