using ButceYonet.Application.Application.Shared;
using ButceYonet.Application.Application.SpendingChange;
using FluentValidation;

namespace ButceYonet.Application.Application.Features.SpendingChangeReports.GetSpendingChangeReport;

public class GetSpendingChangeReportQueryValidator : AbstractValidator<GetSpendingChangeReportQuery>
{
    public GetSpendingChangeReportQueryValidator()
    {
        RuleFor(p => p.CurrencyId)
            .GreaterThan(0)
            .WithMessage("Para birimi seçilmelidir.");

        RuleFor(p => p.PeriodStartDay)
            .InclusiveBetween(BudgetPeriodCalculator.MinStartDay, BudgetPeriodCalculator.MaxStartDay)
            .When(p => p.PeriodStartDay.HasValue)
            .WithMessage("Dönem başlangıç günü 1 ile 28 arasında olmalıdır.");

        RuleFor(p => p.CompareTo)
            .Must(c => SpendingCompareTo.All.Contains(c))
            .When(p => !string.IsNullOrEmpty(p.CompareTo))
            .WithMessage("Karşılaştırma previousPeriod, samePeriodLastYear veya threeMonthAverage olmalıdır.");

        RuleFor(p => p.TopN)
            .InclusiveBetween(1, 20)
            .When(p => p.TopN.HasValue)
            .WithMessage("TopN 1 ile 20 arasında olmalıdır.");

        When(p => !string.IsNullOrEmpty(p.Period), () =>
        {
            RuleFor(p => p.Period)
                .Matches(@"^\d{4}-(0[1-9]|1[0-2])$")
                .WithMessage("Dönem YYYY-MM biçiminde olmalıdır.");

            RuleFor(p => p)
                .Must(p => !p.TryGetPeriod(out var period) ||
                           !SpendingChangePeriodResolver.IsFuture(period, p.StartDay, AppTime.Today))
                .WithName("Period")
                .WithMessage("Gelecek bir dönem sorgulanamaz.");
        });
    }
}
