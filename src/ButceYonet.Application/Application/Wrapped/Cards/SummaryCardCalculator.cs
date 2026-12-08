using ButceYonet.Application.Domain.Enums;

namespace ButceYonet.Application.Application.Wrapped.Cards;

/// <summary>Gelir, gider, net ve birikim oranı. Uygulamadaki raporlarla tutarlı olsun diye rapor tablolarından okunur.</summary>
public class SummaryCardCalculator : IWrappedCardCalculator
{
    public string Type => WrappedCardTypes.Summary;
    public int Order => 1;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var main = ctx.Data.NonCategorized.Where(r => r.CurrencyId == ctx.CurrencyId).ToList();
        var income = main.Where(r => r.TransactionType == TransactionTypes.Income).Sum(r => r.Amount);
        var expense = main.Where(r => r.TransactionType == TransactionTypes.Expense).Sum(r => r.Amount);
        var net = income - expense;

        var otherCurrencies = ctx.Data.NonCategorized
            .Where(r => r.CurrencyId != ctx.CurrencyId && r.TransactionType == TransactionTypes.Expense)
            .GroupBy(r => r.CurrencyId)
            .Select(g => new { CurrencyId = g.Key, Expense = g.Sum(r => r.Amount) })
            .Where(x => x.Expense > 0)
            .OrderByDescending(x => x.Expense)
            .Select(x => new OtherCurrencyData(
                ctx.Data.Currencies.TryGetValue(x.CurrencyId, out var c) ? c.Code : x.CurrencyId.ToString(),
                WrappedContext.Round(x.Expense)))
            .ToList();

        // Oranlar 0-1 arası (sözleşme); gideri gelirini aşan kullanıcıda birikim oranı 0.
        var savingsRate = Math.Clamp(WrappedContext.Ratio(net, income), 0m, 1m);

        return Task.FromResult<WrappedCard?>(new WrappedCard(Type, new SummaryCardData(
            WrappedContext.Round(income),
            WrappedContext.Round(expense),
            WrappedContext.Round(net),
            savingsRate,
            otherCurrencies)));
    }
}
