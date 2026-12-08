namespace ButceYonet.Application.Domain.Enums;

public enum EngagementSignalType
{
    GoalProgressMilestone = 1,
    GoalCompleted = 2,
    GoalDeadlineApproaching = 3,
    StreakMilestone = 4,
    InactivityWarning = 5,
    AnomalousSpending = 6,
    BudgetThresholdReached = 7,
    BudgetExceeded = 8,
    YearInReviewReady = 9,

    // 10 tekrarlayan işlem tespiti için ayrıldı (docs/recurring-detection.md).
    FinancialHealthScoreReady = 11
}
