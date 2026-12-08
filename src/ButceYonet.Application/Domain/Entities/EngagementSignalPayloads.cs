namespace ButceYonet.Application.Domain.Entities;

public class GoalProgressSignalPayload
{
    public string GoalName { get; set; }
    public int Percentage { get; set; }
    public decimal TargetAmount { get; set; }
    public decimal CurrentAmount { get; set; }
    public int CurrencyId { get; set; }
}

public class GoalDeadlineApproachingSignalPayload
{
    public string GoalName { get; set; }
    public int DaysRemaining { get; set; }
    public decimal RemainingAmount { get; set; }
    public int CurrencyId { get; set; }
}

public class StreakMilestoneSignalPayload
{
    public int StreakDays { get; set; }
}

public class InactivityWarningSignalPayload
{
    public int DaysSinceLastTransaction { get; set; }
}

public class AnomalousSpendingSignalPayload
{
    public string TransactionName { get; set; }
    public decimal Amount { get; set; }
    public decimal AverageAmount { get; set; }
    public decimal Ratio { get; set; }
    public int CurrencyId { get; set; }
    public int CategoryLabelId { get; set; }
}

public class BudgetSignalPayload
{
    /// <summary>Genel (etiketsiz) bütçede null</summary>
    public string LabelName { get; set; }
    public int Percentage { get; set; }
    public decimal BudgetAmount { get; set; }
    public decimal SpentAmount { get; set; }
    public int CurrencyId { get; set; }
    public DateTime PeriodStart { get; set; }
}

public class YearInReviewReadySignalPayload
{
    public int Year { get; set; }
    public string Persona { get; set; }
}

/// <summary>Aylık finansal sağlık skoru hazır. Bkz. docs/financial-health-score.md › 10.</summary>
public class FinancialHealthSignalPayload
{
    /// <summary>Değerlendirilen ayın ilk günü.</summary>
    public DateTime Period { get; set; }
    public int Score { get; set; }

    /// <summary>Önceki ayın skoru yoksa null (ilk skor).</summary>
    public int? ScoreChange { get; set; }
    public string? TopMoverCode { get; set; }
}
