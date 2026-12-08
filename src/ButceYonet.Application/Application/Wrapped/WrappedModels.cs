using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Infrastructure.Configuration;

namespace ButceYonet.Application.Application.Wrapped;

/// <summary>Kart hesaplama mantığının sürümü. Artırılırsa job eski satırları yeniden hesaplar (ShareToken/ViewedAt korunur).</summary>
public static class WrappedVersion
{
    public const int Current = 1;

    /// <summary>Wrapped'ın ilk yılı; daha eski yıllar istenemez.</summary>
    public const int FirstYear = 2026;
}

public static class WrappedCardTypes
{
    public const string Summary = "Summary";
    public const string TopLabel = "TopLabel";
    public const string TopLabels = "TopLabels";
    public const string PeakMonth = "PeakMonth";
    public const string LowestMonth = "LowestMonth";
    public const string BiggestExpense = "BiggestExpense";
    public const string FavoritePlace = "FavoritePlace";
    public const string SpendingHabit = "SpendingHabit";
    public const string Consistency = "Consistency";
    public const string Goals = "Goals";
    public const string BudgetDiscipline = "BudgetDiscipline";
    public const string Subscriptions = "Subscriptions";
    public const string Persona = "Persona";
}

public static class WrappedPersonas
{
    public const string Saver = "SAVER";
    public const string GoalHunter = "GOAL_HUNTER";
    public const string Disciplined = "DISCIPLINED";
    public const string Foodie = "FOODIE";
    public const string Traveler = "TRAVELER";
    public const string BudgetKeeper = "BUDGET_KEEPER";
    public const string Balanced = "BALANCED";
}

/// <summary>Tek bir kart. Data, kart tipine özel record'dur ve camelCase JSON olarak saklanır.</summary>
public record WrappedCard(string Type, object Data);

public interface IWrappedCardCalculator
{
    string Type { get; }
    int Order { get; }

    /// <summary>null dönerse kart gösterilmez (örn. hedefi olmayan kullanıcı).</summary>
    Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct);
}

/// <summary>
/// Bir kullanıcının bir yıllık verisi. Kartlar ayrı ayrı sorgu atmasın diye WrappedDataLoader tarafından tek seferde yüklenir.
/// Tüm tarihler uygulama yerel saatindedir (bkz. AppTime).
/// </summary>
public class WrappedData
{
    public List<WrappedTransaction> Transactions { get; init; } = new();
    public List<WrappedReportRow> NonCategorized { get; init; } = new();
    public List<WrappedLabelReportRow> Categorized { get; init; } = new();
    public List<Goal> Goals { get; init; } = new();
    public List<Budget> Budgets { get; init; } = new();
    public IBudgetSpendingSnapshot? BudgetSpending { get; init; }
    public List<Subscription> Subscriptions { get; init; } = new();
    public Dictionary<int, Currency> Currencies { get; init; } = new();
}

public record WrappedTransaction(
    int Id,
    string Name,
    decimal Amount,
    int CurrencyId,
    TransactionTypes TransactionType,
    DateTime TransactionDate,
    DateTime CreateTime,
    int? GoalId);

public record WrappedReportRow(int CurrencyId, TransactionTypes TransactionType, DateTime Term, decimal Amount);

public record WrappedLabelReportRow(int UserLabelId, string LabelName, int CurrencyId, TransactionTypes TransactionType, DateTime Term, decimal Amount);

/// <summary>Kart hesaplama bağlamı. RangeStart dahil, RangeEnd hariç (yerel saat).</summary>
public class WrappedContext
{
    public int UserId { get; init; }
    public int Year { get; init; }
    public int CurrencyId { get; init; }
    public DateTime RangeStart { get; init; }
    public DateTime RangeEnd { get; init; }
    public IReadOnlyList<int> NotebookIds { get; init; } = Array.Empty<int>();
    public WrappedData Data { get; init; } = new();
    public WrappedOptions Options { get; init; } = new();

    /// <summary>Bu ana kadar üretilmiş kartlar (Order sırasıyla). Persona gibi türetilmiş kartlar bunları okur.</summary>
    public List<WrappedCard> Cards { get; } = new();

    public T? Card<T>(string type) where T : class =>
        Cards.FirstOrDefault(c => c.Type == type)?.Data as T;

    /// <summary>Ana para birimindeki, silinmemiş işlemler.</summary>
    public IEnumerable<WrappedTransaction> MainTransactions(TransactionTypes type) =>
        Data.Transactions.Where(t => t.CurrencyId == CurrencyId && t.TransactionType == type);

    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal Ratio(decimal part, decimal total) =>
        total <= 0 ? 0 : Math.Round(part / total, 4, MidpointRounding.AwayFromZero);
}
