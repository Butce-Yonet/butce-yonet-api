using ButceYonet.Application.Application.Wrapped;
using ButceYonet.Application.Infrastructure.Configuration;
using FluentValidation;

namespace ButceYonet.Application.Application.Features.Wrapped.GetWrapped;

public class GetWrappedQueryValidator : AbstractValidator<GetWrappedQuery>
{
    public GetWrappedQueryValidator(WrappedOptions options)
    {
        RuleFor(p => p.Year).ValidWrappedYear(options);
    }
}
