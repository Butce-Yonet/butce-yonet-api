namespace ButceYonet.Application.Application.SpendingChange;

public static class SpendingChangeTypes
{
    public const string Increased = "increased";
    public const string Decreased = "decreased";
    public const string New = "new";
    public const string Gone = "gone";
    public const string Unchanged = "unchanged";
}

public record SpendingLabelAmount(int LabelId, string Name, string ColorCode, bool IsDeleted, decimal Previous, decimal Current);

public record SpendingChangeItem(
    int LabelId, string Name, string ColorCode, bool IsDeleted,
    decimal PreviousAmount, decimal CurrentAmount, decimal Delta, decimal? DeltaPercent, string ChangeType);

public record SpendingOtherLabels(int Count, decimal PreviousAmount, decimal CurrentAmount, decimal Delta);

public record SpendingChangeResult(
    decimal PreviousTotal,
    decimal CurrentTotal,
    decimal TotalDelta,
    decimal? TotalDeltaPercent,
    IReadOnlyList<SpendingChangeItem> Items,
    SpendingOtherLabels? OtherLabels,
    decimal MultiLabelAdjustment,
    IReadOnlyList<int> DriverLabelIds);

/// <summary>
/// Etiket kalemlerini, sıralamayı ve köprüyü kurar. Saf; bkz. docs/spending-change-analysis.md › 5.2–5.4.
/// </summary>
public static class SpendingChangeBuilder
{
    public const decimal Tolerance = 0.01m;
    public const int DriverLabelCount = 3;

    public static SpendingChangeResult Build(decimal previousTotal, decimal currentTotal, IEnumerable<SpendingLabelAmount> labels, int topN)
    {
        var all = labels
            .Where(l => l.Previous != 0 || l.Current != 0)
            .Select(ToItem)
            .ToList();

        var ordered = all
            .OrderByDescending(i => Math.Abs(i.Delta))
            .ThenByDescending(i => i.CurrentAmount)
            .ThenBy(i => i.LabelId)
            .ToList();

        var items = ordered
            .Where(i => i.ChangeType != SpendingChangeTypes.Unchanged)
            .Take(topN)
            .ToList();

        var rest = ordered.Except(items).ToList();
        var other = rest.Count == 0
            ? null
            : new SpendingOtherLabels(
                rest.Count,
                rest.Sum(i => i.PreviousAmount),
                rest.Sum(i => i.CurrentAmount),
                rest.Sum(i => i.Delta));

        var totalDelta = currentTotal - previousTotal;
        var adjustment = totalDelta - all.Sum(i => i.Delta);

        var drivers = all
            .Where(i => i.ChangeType is SpendingChangeTypes.Increased or SpendingChangeTypes.New)
            .OrderByDescending(i => i.Delta)
            .ThenByDescending(i => i.CurrentAmount)
            .Take(DriverLabelCount)
            .Select(i => i.LabelId)
            .ToList();

        return new SpendingChangeResult(
            previousTotal,
            currentTotal,
            totalDelta,
            Percent(totalDelta, previousTotal),
            items,
            other,
            Math.Abs(adjustment) < Tolerance ? 0 : adjustment,
            drivers);
    }

    public static SpendingChangeItem ToItem(SpendingLabelAmount l)
    {
        var delta = l.Current - l.Previous;
        return new SpendingChangeItem(
            l.LabelId, l.Name, l.ColorCode, l.IsDeleted,
            l.Previous, l.Current, delta, Percent(delta, l.Previous), ChangeType(l.Previous, l.Current));
    }

    public static string ChangeType(decimal previous, decimal current)
    {
        var delta = current - previous;
        if (Math.Abs(delta) < Tolerance) return SpendingChangeTypes.Unchanged;
        if (previous <= 0 && current > 0) return SpendingChangeTypes.New;
        if (previous > 0 && current <= 0) return SpendingChangeTypes.Gone;
        return delta > 0 ? SpendingChangeTypes.Increased : SpendingChangeTypes.Decreased;
    }

    public static decimal? Percent(decimal delta, decimal previous) =>
        previous > 0 ? Math.Round(delta / previous * 100, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>threeMonthAverage: dönem tutarlarının ortalaması, 2 ondalık. Tek dönemde tutarın kendisi.</summary>
    public static decimal Average(IReadOnlyCollection<decimal> amounts) =>
        amounts.Count <= 1 ? amounts.Sum() : Math.Round(amounts.Sum() / amounts.Count, 2, MidpointRounding.AwayFromZero);
}
