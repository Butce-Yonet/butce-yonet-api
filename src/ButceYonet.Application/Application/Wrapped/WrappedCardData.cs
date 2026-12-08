namespace ButceYonet.Application.Application.Wrapped;

// Kart payload'ları. Alan adları istemci sözleşmesidir (docs/wrapped.md › API sözleşmesi):
// var olan bir alan kaldırılmaz veya tipi değiştirilmez; gerekirse WrappedVersion artırılır.

public record SummaryCardData(decimal Income, decimal Expense, decimal Net, decimal SavingsRate, List<OtherCurrencyData> OtherCurrencies);

public record OtherCurrencyData(string Code, decimal Expense);

public record TopLabelCardData(int LabelId, string LabelName, decimal Amount, decimal Share);

public record TopLabelsCardData(List<TopLabelItemData> Items);

public record TopLabelItemData(int LabelId, string LabelName, decimal Amount, decimal Share);

public record MonthCardData(int Month, decimal Amount);

public record BiggestExpenseCardData(string Name, decimal Amount, string Date);

public record FavoritePlaceCardData(string Name, int Count, decimal Amount);

public record SpendingHabitCardData(int DayOfWeek, decimal Share);

public record ConsistencyCardData(int TransactionCount, int LongestStreak, int ActiveDays);

public record GoalsCardData(int Completed, int Total, decimal Saved);

public record BudgetDisciplineCardData(int MonthsWithin, int MonthsTracked);

public record SubscriptionsCardData(int Count, decimal YearlyCost);

public record PersonaCardData(string Code);
