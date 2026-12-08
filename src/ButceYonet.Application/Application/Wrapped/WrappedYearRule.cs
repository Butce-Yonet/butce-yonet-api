using ButceYonet.Application.Application.Shared;
using ButceYonet.Application.Infrastructure.Configuration;
using FluentValidation;

namespace ButceYonet.Application.Application.Wrapped;

public static class WrappedYearRule
{
    /// <summary>
    /// Geçerli yıl: FirstYear ile geçen yıl arası. Test için Wrapped:ForceYear verilmişse o yıl da geçerlidir
    /// (örn. Aralık 2026'da 2026 özetini iç testte açabilmek için).
    /// </summary>
    public static bool IsValid(int year, WrappedOptions options) =>
        year >= WrappedVersion.FirstYear && (year <= AppTime.Today.Year - 1 || year == options.ForceYear);

    public static IRuleBuilderOptions<T, int> ValidWrappedYear<T>(this IRuleBuilder<T, int> rule, WrappedOptions options) =>
        rule.Must(year => IsValid(year, options)).WithMessage("Invalid year.");
}
