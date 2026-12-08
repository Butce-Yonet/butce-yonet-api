namespace ButceYonet.Application.Application.Shared;

/// <summary>Ardışık aktif gün (streak) hesapları. EngagementSignalJob ve Wrapped ortak kullanır.</summary>
public static class StreakCalculator
{
    /// <summary>asOfDate'ten geriye doğru kesintisiz aktif gün sayısı.</summary>
    public static int CurrentStreak(IReadOnlySet<DateTime> activeDates, DateTime asOfDate)
    {
        var streak = 0;
        var cursor = asOfDate.Date;

        while (activeDates.Contains(cursor))
        {
            streak++;
            cursor = cursor.AddDays(-1);
        }

        return streak;
    }

    /// <summary>Kümedeki en uzun kesintisiz aktif gün serisi.</summary>
    public static int LongestStreak(IEnumerable<DateTime> activeDates)
    {
        var longest = 0;
        var current = 0;
        DateTime? previous = null;

        foreach (var date in activeDates.Select(d => d.Date).Distinct().OrderBy(d => d))
        {
            current = previous.HasValue && (date - previous.Value).Days == 1 ? current + 1 : 1;
            longest = Math.Max(longest, current);
            previous = date;
        }

        return longest;
    }
}
