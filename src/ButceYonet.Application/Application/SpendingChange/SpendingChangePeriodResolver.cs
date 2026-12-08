using ButceYonet.Application.Application.Shared;

namespace ButceYonet.Application.Application.SpendingChange;

public static class SpendingCompareTo
{
    public const string PreviousPeriod = "previousPeriod";
    public const string SamePeriodLastYear = "samePeriodLastYear";
    public const string ThreeMonthAverage = "threeMonthAverage";

    public static readonly string[] All = { PreviousPeriod, SamePeriodLastYear, ThreeMonthAverage };
}

public record DateRange(DateTime Start, DateTime End);

public record SpendingChangePeriods(
    DateRange Current,
    IReadOnlyList<DateRange> Comparisons,
    bool IsPartial,
    int DaysCompared)
{
    /// <summary>Karşılaştırmanın en erken başı – en geç sonu (threeMonthAverage'da üç dönemi kapsar).</summary>
    public DateRange ComparisonSpan => new(Comparisons.Min(c => c.Start), Comparisons.Max(c => c.End));
}

/// <summary>
/// Fark analizinin şimdiki ve karşılaştırma aralıklarını belirler. Saf; bkz. docs/spending-change-analysis.md › 4.
/// </summary>
public static class SpendingChangePeriodResolver
{
    /// <summary>`period` (YYYY-MM) verilmişse o ayın `startDay`'inde başlayan dönemin başı; yoksa bugünü içeren dönemin başı.</summary>
    public static DateTime ResolveStart(DateTime? periodMonth, int startDay, DateTime today)
    {
        startDay = Math.Clamp(startDay, BudgetPeriodCalculator.MinStartDay, BudgetPeriodCalculator.MaxStartDay);

        return periodMonth.HasValue
            ? new DateTime(periodMonth.Value.Year, periodMonth.Value.Month, startDay)
            : BudgetPeriodCalculator.GetPeriod(startDay, today).Start;
    }

    /// <summary>Dönem bugünden sonra başlıyorsa gelecektir.</summary>
    public static bool IsFuture(DateTime periodMonth, int startDay, DateTime today) =>
        ResolveStart(periodMonth, startDay, today) > today.Date;

    public static SpendingChangePeriods Resolve(DateTime? periodMonth, int startDay, string compareTo, DateTime today)
    {
        today = today.Date;
        var start = ResolveStart(periodMonth, startDay, today);
        var fullEnd = start.AddMonths(1).AddDays(-1);

        var isPartial = start <= today && today <= fullEnd;
        var end = isPartial ? today : fullEnd;
        var days = (end - start).Days + 1;

        var comparisonStarts = compareTo switch
        {
            SpendingCompareTo.SamePeriodLastYear => new[] { start.AddMonths(-12) },
            SpendingCompareTo.ThreeMonthAverage => new[] { start.AddMonths(-3), start.AddMonths(-2), start.AddMonths(-1) },
            _ => new[] { start.AddMonths(-1) },
        };

        var comparisons = comparisonStarts
            .Select(s => ToRange(s, isPartial ? days : (int?)null))
            .ToList();

        return new SpendingChangePeriods(new DateRange(start, end), comparisons, isPartial, days);
    }

    /// <summary>Dönemin tamamı ya da ilk `days` günü; dönem uzunluğunu aşmaz.</summary>
    private static DateRange ToRange(DateTime start, int? days)
    {
        var fullEnd = start.AddMonths(1).AddDays(-1);
        if (!days.HasValue)
            return new DateRange(start, fullEnd);

        var end = start.AddDays(days.Value - 1);
        return new DateRange(start, end > fullEnd ? fullEnd : end);
    }
}
