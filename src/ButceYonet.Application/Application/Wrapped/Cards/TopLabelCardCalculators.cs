using ButceYonet.Application.Domain.Enums;

namespace ButceYonet.Application.Application.Wrapped.Cards;

internal static class LabelRanking
{
    public const int TopCount = 5;

    /// <summary>Ana para birimindeki giderlerin etiket bazlı sıralaması. Pay, toplam gidere (etiketsiz dahil) göredir.</summary>
    public static List<TopLabelItemData> Rank(WrappedContext ctx)
    {
        var totalExpense = ctx.Data.NonCategorized
            .Where(r => r.CurrencyId == ctx.CurrencyId && r.TransactionType == TransactionTypes.Expense)
            .Sum(r => r.Amount);

        return ctx.Data.Categorized
            .Where(r => r.CurrencyId == ctx.CurrencyId && r.TransactionType == TransactionTypes.Expense)
            .GroupBy(r => new { r.UserLabelId, r.LabelName })
            .Select(g => new { g.Key.UserLabelId, g.Key.LabelName, Amount = g.Sum(r => r.Amount) })
            .Where(x => x.Amount > 0)
            .OrderByDescending(x => x.Amount)
            .ThenBy(x => x.UserLabelId)
            .Select(x => new TopLabelItemData(
                x.UserLabelId,
                x.LabelName,
                WrappedContext.Round(x.Amount),
                Math.Min(1m, WrappedContext.Ratio(x.Amount, totalExpense))))
            .ToList();
    }
}

public class TopLabelCardCalculator : IWrappedCardCalculator
{
    public string Type => WrappedCardTypes.TopLabel;
    public int Order => 2;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var top = LabelRanking.Rank(ctx).FirstOrDefault();
        return Task.FromResult(top is null
            ? null
            : new WrappedCard(Type, new TopLabelCardData(top.LabelId, top.LabelName, top.Amount, top.Share)));
    }
}

public class TopLabelsCardCalculator : IWrappedCardCalculator
{
    public string Type => WrappedCardTypes.TopLabels;
    public int Order => 3;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var items = LabelRanking.Rank(ctx).Take(LabelRanking.TopCount).ToList();

        // Tek etiket zaten TopLabel kartında; liste kartı en az iki etiketle anlamlı.
        return Task.FromResult(items.Count < 2
            ? null
            : new WrappedCard(Type, new TopLabelsCardData(items)));
    }
}
