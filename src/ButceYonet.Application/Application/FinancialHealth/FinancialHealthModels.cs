namespace ButceYonet.Application.Application.FinancialHealth;

/// <summary>Bileşen kodları. Bkz. docs/financial-health-score.md › 3.</summary>
public static class FinancialHealthComponentCodes
{
    public const string SavingsRate = "SAVINGS_RATE";
    public const string BudgetAdherence = "BUDGET_ADHERENCE";
    public const string SavingsCushion = "SAVINGS_CUSHION";
    public const string CashFlow = "CASH_FLOW";
    public const string Tracking = "TRACKING";
}

/// <summary>Öneri kodları. Metinler istemcide lokalize edilir. Bkz. docs/financial-health-score.md › 7.3.</summary>
public static class FinancialHealthActionCodes
{
    public const string AddIncome = "ADD_INCOME";
    public const string BudgetExceeded = "BUDGET_EXCEEDED";
    public const string LabelTransactions = "LABEL_TRANSACTIONS";
    public const string BuildCushion = "BUILD_CUSHION";
    public const string CreateBudget = "CREATE_BUDGET";
    public const string NegativeMonths = "NEGATIVE_MONTHS";
    public const string TrackMore = "TRACK_MORE";
}

public static class FinancialHealthBands
{
    public const string AtRisk = "AT_RISK";
    public const string Developing = "DEVELOPING";
    public const string Good = "GOOD";
    public const string Excellent = "EXCELLENT";
}

/// <summary>Ana para birimindeki bir ayın gelir/gider toplamı (rapor tablosundan).</summary>
public sealed record FinancialHealthMonth(DateTime Month, decimal Income, decimal Expense)
{
    public decimal Net => Income - Expense;
}

/// <summary>Skor hesabının tüm girdileri. Saf hesaplayıcı yalnızca bunu görür.</summary>
public sealed class FinancialHealthInput
{
    /// <summary>Değerlendirilen ayın ilk günü.</summary>
    public DateTime Period { get; init; }

    /// <summary>Pencerede en çok işlemi olan para birimi; işlem yoksa null.</summary>
    public int? CurrencyId { get; init; }

    /// <summary>Pencere ayları (period ve önceki 2 ay), eskiden yeniye. Ana para birimi.</summary>
    public IReadOnlyList<FinancialHealthMonth> Months { get; init; } = Array.Empty<FinancialHealthMonth>();

    /// <summary>Ana para birimindeki her bütçenin biten son dönemindeki kullanım yüzdesi (bütçe ekranıyla aynı yuvarlama).</summary>
    public IReadOnlyList<decimal> BudgetPercentages { get; init; } = Array.Empty<decimal>();

    /// <summary>Ana para birimindeki hedeflerin CurrentAmount toplamı (hesaplama anındaki değer).</summary>
    public decimal GoalSavings { get; init; }

    /// <summary>Period içinde işlem girilen (CreateTime) gün sayısı.</summary>
    public int ActiveDays { get; init; }

    /// <summary>Period içindeki silinmemiş işlem sayısı (tüm para birimleri).</summary>
    public int TransactionCount { get; init; }

    /// <summary>Period içindeki silinmemiş gider sayısı (tüm para birimleri).</summary>
    public int ExpenseCount { get; init; }

    /// <summary>Period içindeki etiketsiz (IsMatched = false) gider sayısı.</summary>
    public int UnlabeledExpenseCount { get; init; }
}

public sealed class FinancialHealthComponent
{
    public string Code { get; init; } = "";
    public bool Available { get; init; }
    public decimal? RawValue { get; init; }
    public decimal? Score { get; init; }
    public int Weight { get; init; }
    public Dictionary<string, decimal>? Detail { get; init; }
}

public sealed class FinancialHealthAction
{
    public string Code { get; init; } = "";
    public Dictionary<string, decimal> Params { get; init; } = new();
}

public sealed class FinancialHealthResult
{
    public bool IsScored { get; init; }
    public int? Score { get; init; }
    public string? Band { get; init; }
    public IReadOnlyList<FinancialHealthComponent> Components { get; init; } = Array.Empty<FinancialHealthComponent>();
    public IReadOnlyList<FinancialHealthAction> Actions { get; init; } = Array.Empty<FinancialHealthAction>();
}
