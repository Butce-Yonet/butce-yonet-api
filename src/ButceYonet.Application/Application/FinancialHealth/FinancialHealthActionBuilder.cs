namespace ButceYonet.Application.Application.FinancialHealth;

/// <summary>
/// En fazla 3 iyileştirme önerisi, sabit öncelik sırasıyla. Saf. Bkz. docs/financial-health-score.md › 7.3.
/// </summary>
public static class FinancialHealthActionBuilder
{
    public const int MaxActions = 3;
    public const decimal UnlabeledRatioThreshold = 0.10m;
    public const decimal CushionScoreThreshold = 50m;
    public const int CushionTargetMonths = 3;
    public const int TrackMoreActiveDays = 10;

    public static IReadOnlyList<FinancialHealthAction> Build(FinancialHealthInput input, IReadOnlyList<FinancialHealthComponent> components)
    {
        FinancialHealthComponent? Get(string code) => components.FirstOrDefault(c => c.Code == code);

        var savingsRate = Get(FinancialHealthComponentCodes.SavingsRate);
        var cashFlow = Get(FinancialHealthComponentCodes.CashFlow);
        var cushion = Get(FinancialHealthComponentCodes.SavingsCushion);

        var actions = new List<FinancialHealthAction>();

        // 1. Gelir girilmemiş
        if (savingsRate is { Available: false } || cashFlow is { Available: false })
            actions.Add(Action(FinancialHealthActionCodes.AddIncome));

        // 2. Aşılan bütçe (bileşenle tutarlı: %100'ün üstü)
        var exceeded = input.BudgetPercentages.Count(p => p > 100m);
        if (exceeded > 0)
            actions.Add(Action(FinancialHealthActionCodes.BudgetExceeded, ("count", exceeded)));

        // 3. Etiketsiz gider oranı > %10
        if (input.ExpenseCount > 0 && (decimal)input.UnlabeledExpenseCount / input.ExpenseCount > UnlabeledRatioThreshold)
            actions.Add(Action(FinancialHealthActionCodes.LabelTransactions, ("count", input.UnlabeledExpenseCount)));

        // 4. Yastık zayıf
        if (cushion is { Available: true } && cushion.Score < CushionScoreThreshold)
        {
            var target = RoundUpToStep(FinancialHealthCalculator.AverageMonthlyExpense(input) * CushionTargetMonths);
            actions.Add(Action(FinancialHealthActionCodes.BuildCushion, ("targetAmount", target)));
        }

        // 5. Bütçe yok
        if (input.BudgetPercentages.Count == 0)
            actions.Add(Action(FinancialHealthActionCodes.CreateBudget));

        // 6. Ekside kapanan ay
        if (cashFlow is { Available: true })
        {
            var negative = input.Months.Count(m => m.Net < 0);
            if (negative > 0)
                actions.Add(Action(FinancialHealthActionCodes.NegativeMonths, ("count", negative)));
        }

        // 7. Seyrek takip
        if (input.ActiveDays < TrackMoreActiveDays)
            actions.Add(Action(FinancialHealthActionCodes.TrackMore, ("activeDays", input.ActiveDays)));

        return actions.Take(MaxActions).ToList();
    }

    /// <summary>
    /// Kullanıcıya gösterilecek "yuvarlak" hedef: iki anlamlı basamağa yukarı yuvarlanır
    /// (97.940 → 98.000, 8.420 → 8.500, 640 → 640).
    /// </summary>
    public static decimal RoundUpToStep(decimal amount)
    {
        if (amount <= 0)
            return 0;

        var digits = (int)Math.Floor(Math.Log10((double)amount)) + 1;
        var step = digits <= 2 ? 1m : (decimal)Math.Pow(10, digits - 2);
        return Math.Ceiling(amount / step) * step;
    }

    private static FinancialHealthAction Action(string code, params (string Key, decimal Value)[] parameters) => new()
    {
        Code = code,
        Params = parameters.ToDictionary(p => p.Key, p => p.Value)
    };
}
