using System.Globalization;
using ButceYonet.Application.Application.Shared;
using ButceYonet.Application.Domain.Enums;

namespace ButceYonet.Application.Application.Wrapped.Cards;

public class BiggestExpenseCardCalculator : IWrappedCardCalculator
{
    public string Type => WrappedCardTypes.BiggestExpense;
    public int Order => 6;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var biggest = ctx.MainTransactions(TransactionTypes.Expense)
            .OrderByDescending(t => t.Amount)
            .ThenBy(t => t.TransactionDate)
            .FirstOrDefault();

        return Task.FromResult(biggest is null
            ? null
            : new WrappedCard(Type, new BiggestExpenseCardData(
                biggest.Name?.Trim() ?? string.Empty,
                WrappedContext.Round(biggest.Amount),
                biggest.TransactionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))));
    }
}

/// <summary>En sık tekrar eden işlem adı (trim + küçük harf), en az MinCount tekrar.</summary>
public class FavoritePlaceCardCalculator : IWrappedCardCalculator
{
    private const int MinCount = 3;
    private static readonly CultureInfo Turkish = new("tr-TR");

    public string Type => WrappedCardTypes.FavoritePlace;
    public int Order => 7;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var favorite = ctx.MainTransactions(TransactionTypes.Expense)
            .Select(t => new { Name = Normalize(t.Name), t.Amount })
            .Where(t => t.Name.Length > 0)
            .GroupBy(t => t.Name)
            .Select(g => new { Name = g.Key, Count = g.Count(), Amount = g.Sum(t => t.Amount) })
            .Where(x => x.Count >= MinCount)
            .OrderByDescending(x => x.Count)
            .ThenByDescending(x => x.Amount)
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .FirstOrDefault();

        return Task.FromResult(favorite is null
            ? null
            : new WrappedCard(Type, new FavoritePlaceCardData(favorite.Name, favorite.Count, WrappedContext.Round(favorite.Amount))));
    }

    internal static string Normalize(string name) =>
        string.Join(' ', (name ?? string.Empty).Trim().ToLower(Turkish).Split(' ', StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>En çok harcama yapılan haftanın günü (ISO: 1 = Pazartesi, 7 = Pazar). Saat verisi kullanılmaz.</summary>
public class SpendingHabitCardCalculator : IWrappedCardCalculator
{
    public string Type => WrappedCardTypes.SpendingHabit;
    public int Order => 8;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var expenses = ctx.MainTransactions(TransactionTypes.Expense).ToList();
        var total = expenses.Sum(t => t.Amount);
        if (total <= 0)
            return Task.FromResult<WrappedCard?>(null);

        var top = expenses
            .GroupBy(t => IsoDayOfWeek(t.TransactionDate))
            .Select(g => new { Day = g.Key, Amount = g.Sum(t => t.Amount) })
            .OrderByDescending(x => x.Amount)
            .ThenBy(x => x.Day)
            .First();

        return Task.FromResult<WrappedCard?>(new WrappedCard(Type, new SpendingHabitCardData(top.Day, WrappedContext.Ratio(top.Amount, total))));
    }

    internal static int IsoDayOfWeek(DateTime date) => date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;
}

/// <summary>
/// İşlem sayısı (tüm para birimleri), aktif gün ve en uzun seri. Seri ve aktif gün, EngagementSignalJob'daki gibi
/// CreateTime'a göre hesaplanır: kullanıcı geçmişe tarihli işlem girebilir, CreateTime uygulamayı fiilen kullandığı günü gösterir.
/// </summary>
public class ConsistencyCardCalculator : IWrappedCardCalculator
{
    public string Type => WrappedCardTypes.Consistency;
    public int Order => 9;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var activeDates = ctx.Data.Transactions
            .Select(t => t.CreateTime.Date)
            .Where(d => d >= ctx.RangeStart && d < ctx.RangeEnd)
            .ToHashSet();

        return Task.FromResult<WrappedCard?>(new WrappedCard(Type, new ConsistencyCardData(
            ctx.Data.Transactions.Count,
            StreakCalculator.LongestStreak(activeDates),
            activeDates.Count)));
    }
}
