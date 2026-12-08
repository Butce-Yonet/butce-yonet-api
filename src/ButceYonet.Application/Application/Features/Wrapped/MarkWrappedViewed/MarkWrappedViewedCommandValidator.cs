using ButceYonet.Application.Application.Wrapped;
using ButceYonet.Application.Infrastructure.Configuration;
using FluentValidation;

namespace ButceYonet.Application.Application.Features.Wrapped.MarkWrappedViewed;

public class MarkWrappedViewedCommandValidator : AbstractValidator<MarkWrappedViewedCommand>
{
    public MarkWrappedViewedCommandValidator(WrappedOptions options)
    {
        RuleFor(p => p.Year).ValidWrappedYear(options);
    }
}
