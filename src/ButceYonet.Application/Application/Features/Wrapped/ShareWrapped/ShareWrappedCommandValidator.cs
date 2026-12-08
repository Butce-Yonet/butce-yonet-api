using ButceYonet.Application.Application.Wrapped;
using ButceYonet.Application.Infrastructure.Configuration;
using FluentValidation;

namespace ButceYonet.Application.Application.Features.Wrapped.ShareWrapped;

public class ShareWrappedCommandValidator : AbstractValidator<ShareWrappedCommand>
{
    public ShareWrappedCommandValidator(WrappedOptions options)
    {
        RuleFor(p => p.Year).ValidWrappedYear(options);
    }
}
