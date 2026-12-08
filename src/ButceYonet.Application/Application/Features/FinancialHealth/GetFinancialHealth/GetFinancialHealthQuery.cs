using DotBoil.Entities;
using MediatR;

namespace ButceYonet.Application.Application.Features.FinancialHealth.GetFinancialHealth;

public class GetFinancialHealthQuery : IRequest<BaseResponse>
{
    /// <summary>YYYY-MM. Verilmezse en son hesaplanan ay.</summary>
    public string? Period { get; set; }

    public bool TryGetPeriod(out DateTime period)
    {
        period = default;
        if (string.IsNullOrWhiteSpace(Period))
            return false;

        return DateTime.TryParseExact(Period, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out period);
    }
}
