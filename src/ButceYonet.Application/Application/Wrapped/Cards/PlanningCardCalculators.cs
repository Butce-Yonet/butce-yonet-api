using System.Globalization;
using ButceYonet.Application.Application.Shared;
using ButceYonet.Application.Domain.Enums;

namespace ButceYonet.Application.Application.Wrapped.Cards;

/// <summary>
/// Yıl içinde katkı yapılan ya da oluşturulan hedefler. Hedeflerin tamamlanma tarihi tutulmadığı için
/// "tamamlanan" = bu yıl ilgilenilen ve şu an hedef tutarına ulaşmış hedef.
/// </summary>
public class GoalsCardCalculator : IWrappedCardCalculator
{
    public string Type => WrappedCardTypes.Goals;
    public int Order => 10;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var contributions = ctx.Data.Transactions.Where(t => t.GoalId.HasValue).ToList();
        var contributedGoalIds = contributions.Select(t => t.GoalId!.Value).ToHashSet();

        var goals = ctx.Data.Goals
            .Where(g => contributedGoalIds.Contains(g.Id) || (g.CreateTime >= ctx.RangeStart && g.CreateTime < ctx.RangeEnd))
            .ToList();

        if (goals.Count == 0)
            return Task.FromResult<WrappedCard?>(null);

        var completed = goals.Count(g => g.TargetAmount > 0 && g.CurrentAmount >= g.TargetAmount);
        var saved = contributions.Where(t => t.CurrencyId == ctx.CurrencyId).Sum(t => t.Amount);

        return Task.FromResult<WrappedCard?>(new WrappedCard(Type, new GoalsCardData(completed, goals.Count, WrappedContext.Round(saved))));
    }
}

/// <summary>
/// Ana para birimindeki bütçelerin limit içinde kalındığı aylar. Bir ay, o ay başlayan ve yıl içinde biten
/// dönemi olan her bütçe limit içindeyse "içinde" sayılır. Bütçe o dönem bitmeden oluşturulmuş olmalı.
/// </summary>
public class BudgetDisciplineCardCalculator : IWrappedCardCalculator
{
    public string Type => WrappedCardTypes.BudgetDiscipline;
    public int Order => 11;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var spending = ctx.Data.BudgetSpending;
        if (spending is null)
            return Task.FromResult<WrappedCard?>(null);

        var withinByMonth = new Dictionary<int, bool>();

        foreach (var budget in ctx.Data.Budgets.Where(b => b.CurrencyId == ctx.CurrencyId))
        {
            for (var month = 1; month <= 12; month++)
            {
                // Ayın 28'i her başlangıç günü (1-28) için o ay başlayan dönemin içindedir.
                var (start, end) = BudgetPeriodCalculator.GetPeriod(budget.PeriodStartDay, new DateTime(ctx.Year, month, 28));

                if (end >= ctx.RangeEnd || budget.CreateTime.Date > end)
                    continue;

                var within = spending.GetSpent(budget, start, end) <= budget.Amount;
                withinByMonth[month] = withinByMonth.TryGetValue(month, out var previous) ? previous && within : within;
            }
        }

        if (withinByMonth.Count == 0)
            return Task.FromResult<WrappedCard?>(null);

        return Task.FromResult<WrappedCard?>(new WrappedCard(Type,
            new BudgetDisciplineCardData(withinByMonth.Count(x => x.Value), withinByMonth.Count)));
    }
}

/// <summary>Ana para birimindeki aboneliklerin yıllığa çevrilmiş maliyeti.</summary>
public class SubscriptionsCardCalculator : IWrappedCardCalculator
{
    public string Type => WrappedCardTypes.Subscriptions;
    public int Order => 12;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct)
    {
        var subscriptions = ctx.Data.Subscriptions
            .Where(s => s.CurrencyId == ctx.CurrencyId && s.StartDate < ctx.RangeEnd)
            .Select(s => new { Amount = s.Amount ?? s.LastPaidAmount ?? 0m, s.Frequency, s.Interval })
            .Where(s => s.Amount > 0)
            .ToList();

        if (subscriptions.Count == 0)
            return Task.FromResult<WrappedCard?>(null);

        var yearlyCost = subscriptions.Sum(s => s.Amount * OccurrencesPerYear(s.Frequency, s.Interval));

        return Task.FromResult<WrappedCard?>(new WrappedCard(Type, new SubscriptionsCardData(subscriptions.Count, WrappedContext.Round(yearlyCost))));
    }

    internal static decimal OccurrencesPerYear(RecurringTransactionIntervals frequency, int? interval)
    {
        var every = Math.Max(interval ?? 1, 1);

        return frequency switch
        {
            RecurringTransactionIntervals.Daily => 365m / every,
            RecurringTransactionIntervals.Weekly => 52m / every,
            RecurringTransactionIntervals.Monthly => 12m / every,
            RecurringTransactionIntervals.Yearly => 1m / every,
            // Ayın son günü / ilk-son iş günü / ayın X'i: ayda bir. (XThOfTheMonth'ta Interval ayın günüdür, çarpan değil.)
            _ => 12m
        };
    }
}

/// <summary>Önceki kartların metriklerinden persona. İlk eşleşen kural kazanır (docs/wrapped.md › Persona kuralları).</summary>
public class PersonaCardCalculator : IWrappedCardCalculator
{
    private static readonly CultureInfo Turkish = new("tr-TR");

    public string Type => WrappedCardTypes.Persona;
    public int Order => 100;

    public Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct) =>
        Task.FromResult<WrappedCard?>(new WrappedCard(Type, new PersonaCardData(Resolve(ctx))));

    internal static string Resolve(WrappedContext ctx)
    {
        var summary = ctx.Card<SummaryCardData>(WrappedCardTypes.Summary);
        var goals = ctx.Card<GoalsCardData>(WrappedCardTypes.Goals);
        var consistency = ctx.Card<ConsistencyCardData>(WrappedCardTypes.Consistency);
        var topLabel = ctx.Card<TopLabelCardData>(WrappedCardTypes.TopLabel);
        var budget = ctx.Card<BudgetDisciplineCardData>(WrappedCardTypes.BudgetDiscipline);

        if (summary is not null && summary.SavingsRate >= 0.30m)
            return WrappedPersonas.Saver;

        if (goals is not null && goals.Completed >= 2)
            return WrappedPersonas.GoalHunter;

        if (consistency is not null && consistency.LongestStreak >= 60)
            return WrappedPersonas.Disciplined;

        if (topLabel is not null && Matches(topLabel.LabelName, ctx.Options.FoodLabelNames) && topLabel.Share > 0.25m)
            return WrappedPersonas.Foodie;

        if (topLabel is not null && Matches(topLabel.LabelName, ctx.Options.TravelLabelNames))
            return WrappedPersonas.Traveler;

        if (budget is not null && budget.MonthsTracked > 0 && (decimal)budget.MonthsWithin / budget.MonthsTracked >= 0.80m)
            return WrappedPersonas.BudgetKeeper;

        return WrappedPersonas.Balanced;
    }

    private static bool Matches(string labelName, IEnumerable<string> names) =>
        names.Any(n => string.Compare(n?.Trim(), labelName?.Trim(), Turkish, CompareOptions.IgnoreCase) == 0);
}
