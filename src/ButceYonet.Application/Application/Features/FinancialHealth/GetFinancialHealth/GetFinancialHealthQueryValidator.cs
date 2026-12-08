using ButceYonet.Application.Application.Shared;
using FluentValidation;

namespace ButceYonet.Application.Application.Features.FinancialHealth.GetFinancialHealth;

public class GetFinancialHealthQueryValidator : AbstractValidator<GetFinancialHealthQuery>
{
    public GetFinancialHealthQueryValidator()
    {
        When(p => !string.IsNullOrEmpty(p.Period), () =>
        {
            RuleFor(p => p.Period)
                .Matches(@"^\d{4}-(0[1-9]|1[0-2])$")
                .WithMessage("Dönem YYYY-MM biçiminde olmalıdır.");

            RuleFor(p => p)
                .Must(p => !p.TryGetPeriod(out var period) || period <= new DateTime(AppTime.Today.Year, AppTime.Today.Month, 1))
                .WithName("Period")
                .WithMessage("Gelecek bir ay sorgulanamaz.");
        });
    }
}
