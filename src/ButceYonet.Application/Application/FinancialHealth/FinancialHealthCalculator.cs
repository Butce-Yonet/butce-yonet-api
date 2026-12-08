namespace ButceYonet.Application.Application.FinancialHealth;

/// <summary>
/// Finansal sağlık skoru. Saf; DB'ye dokunmaz. Formüller docs/financial-health-score.md › 3'teki tablodur.
/// Skor = round(Σ ağırlık × puan / Σ ağırlık), yalnızca kullanılabilir bileşenler üzerinden.
/// </summary>
public static class FinancialHealthCalculator
{
    /// <summary>Formül ya da eşikler değişirse artırılır. Eski kayıtlar yeniden hesaplanmaz.</summary>
    public const int CalculationVersion = 1;
    public const int MinAvailableComponents = 3;
    public const int MinTransactions = 10;

    public const decimal SavingsRateTarget = 0.20m;
    public const decimal CushionTargetMonths = 6m;
    public const decimal BudgetSlightlyOverLimit = 110m;
    public const int ActiveDaysTarget = 15;

    public static FinancialHealthResult Calculate(FinancialHealthInput input)
    {
        var components = new List<FinancialHealthComponent>
        {
            SavingsRate(input),
            BudgetAdherence(input),
            SavingsCushion(input),
            CashFlow(input),
            Tracking(input)
        };

        var actions = FinancialHealthActionBuilder.Build(input, components);
        var available = components.Where(c => c.Available).ToList();
        var eligible = input.CurrencyId.HasValue && input.TransactionCount >= MinTransactions && input.ExpenseCount >= 1;

        if (!eligible || available.Count < MinAvailableComponents)
            return new FinancialHealthResult { IsScored = false, Components = components, Actions = actions };

        var weighted = available.Sum(c => c.Weight * c.Score!.Value) / available.Sum(c => c.Weight);
        var score = (int)Math.Round(weighted, 0, MidpointRounding.AwayFromZero);

        return new FinancialHealthResult
        {
            IsScored = true,
            Score = score,
            Band = GetBand(score),
            Components = components,
            Actions = actions
        };
    }

    public static string GetBand(int score) => score switch
    {
        < 40 => FinancialHealthBands.AtRisk,
        < 60 => FinancialHealthBands.Developing,
        < 80 => FinancialHealthBands.Good,
        _ => FinancialHealthBands.Excellent
    };

    // Bütçe ekranındaki yüzdeyle aynı kural: ≤ %100 uyumlu, ≤ %110 yarım, üstü 0.
    public static decimal BudgetPoints(decimal percentage) =>
        percentage <= 100m ? 1m : percentage <= BudgetSlightlyOverLimit ? 0.5m : 0m;

    public static decimal AverageMonthlyExpense(FinancialHealthInput input) =>
        input.Months.Count == 0 ? 0m : input.Months.Sum(m => m.Expense) / input.Months.Count;

    private static FinancialHealthComponent SavingsRate(FinancialHealthInput input)
    {
        var income = input.Months.Sum(m => m.Income);
        if (income <= 0)
            return Unavailable(FinancialHealthComponentCodes.SavingsRate, 30);

        var rate = (income - input.Months.Sum(m => m.Expense)) / income;
        return Available(FinancialHealthComponentCodes.SavingsRate, 30, Round(rate, 4), Clamp01(rate / SavingsRateTarget) * 100);
    }

    private static FinancialHealthComponent BudgetAdherence(FinancialHealthInput input)
    {
        var budgets = input.BudgetPercentages;
        if (budgets.Count == 0)
            return Unavailable(FinancialHealthComponentCodes.BudgetAdherence, 20);

        var average = budgets.Average(BudgetPoints);
        return Available(FinancialHealthComponentCodes.BudgetAdherence, 20, Round(average, 4), average * 100, new Dictionary<string, decimal>
        {
            ["budgetCount"] = budgets.Count,
            ["withinCount"] = budgets.Count(p => p <= 100m),
            ["slightlyOverCount"] = budgets.Count(p => p > 100m && p <= BudgetSlightlyOverLimit),
            ["overCount"] = budgets.Count(p => p > BudgetSlightlyOverLimit)
        });
    }

    private static FinancialHealthComponent SavingsCushion(FinancialHealthInput input)
    {
        var averageExpense = AverageMonthlyExpense(input);
        if (averageExpense <= 0)
            return Unavailable(FinancialHealthComponentCodes.SavingsCushion, 20);

        // Hedefi olmayan kullanıcıda 0: veri eksik değil, yastık yok.
        var months = Math.Max(0m, input.GoalSavings) / averageExpense;
        return Available(FinancialHealthComponentCodes.SavingsCushion, 20, Round(months, 2), Clamp01(months / CushionTargetMonths) * 100);
    }

    private static FinancialHealthComponent CashFlow(FinancialHealthInput input)
    {
        if (input.Months.Count == 0 || input.Months.All(m => m.Income <= 0))
            return Unavailable(FinancialHealthComponentCodes.CashFlow, 15);

        var positive = input.Months.Count(m => m.Net > 0);
        return Available(FinancialHealthComponentCodes.CashFlow, 15, positive, (decimal)positive / input.Months.Count * 100);
    }

    private static FinancialHealthComponent Tracking(FinancialHealthInput input)
    {
        var activity = Clamp01((decimal)input.ActiveDays / ActiveDaysTarget);
        var labeled = input.ExpenseCount > 0 ? 1m - (decimal)input.UnlabeledExpenseCount / input.ExpenseCount : 1m;
        var value = activity * Clamp01(labeled);

        return Available(FinancialHealthComponentCodes.Tracking, 15, Round(value, 4), value * 100, new Dictionary<string, decimal>
        {
            ["activeDays"] = input.ActiveDays,
            ["unlabeledExpenseCount"] = input.UnlabeledExpenseCount,
            ["expenseCount"] = input.ExpenseCount
        });
    }

    private static FinancialHealthComponent Available(string code, int weight, decimal rawValue, decimal score, Dictionary<string, decimal>? detail = null) => new()
    {
        Code = code,
        Available = true,
        RawValue = rawValue,
        Score = Round(score, 1),
        Weight = weight,
        Detail = detail
    };

    private static FinancialHealthComponent Unavailable(string code, int weight) => new()
    {
        Code = code,
        Available = false,
        Weight = weight
    };

    private static decimal Clamp01(decimal value) => Math.Clamp(value, 0m, 1m);

    private static decimal Round(decimal value, int decimals) => Math.Round(value, decimals, MidpointRounding.AwayFromZero);
}
