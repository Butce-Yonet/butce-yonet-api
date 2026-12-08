using System.Globalization;
using ButceYonet.Application.Application.SpendingChange;
using DotBoil.Entities;
using MediatR;

namespace ButceYonet.Application.Application.Features.SpendingChangeReports.GetSpendingChangeReport;

/// <summary>
/// Harcama fark analizi: iki dönem arasındaki gider farkını etiket bazında açıklar.
/// Bkz. docs/spending-change-analysis.md.
/// </summary>
public class GetSpendingChangeReportQuery : IRequest<BaseResponse>
{
    /// <summary>Zorunlu. Analiz bu para birimindeki işlemlerle yapılır.</summary>
    public int CurrencyId { get; set; }

    /// <summary>YYYY-MM. Verilmezse bugünü içeren dönem.</summary>
    public string? Period { get; set; }

    /// <summary>Dönem başlangıç günü, 1–28. Varsayılan 1.</summary>
    public int? PeriodStartDay { get; set; }

    /// <summary>previousPeriod (varsayılan), samePeriodLastYear, threeMonthAverage.</summary>
    public string? CompareTo { get; set; }

    /// <summary>Listelenecek etiket sayısı, 1–20. Varsayılan 8.</summary>
    public int? TopN { get; set; }

    public const int DefaultTopN = 8;

    public int StartDay => PeriodStartDay ?? 1;
    public string Comparison => string.IsNullOrEmpty(CompareTo) ? SpendingCompareTo.PreviousPeriod : CompareTo;
    public int Top => TopN ?? DefaultTopN;

    public bool TryGetPeriod(out DateTime period)
    {
        period = default;
        if (string.IsNullOrWhiteSpace(Period))
            return false;

        return DateTime.TryParseExact(Period, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out period);
    }

    /// <summary>Kısmi dönem gün değişince yenilensin diye anahtarda bugünün tarihi var (handler ekler).</summary>
    public override string ToString()
    {
        return $"DotBoil:ButceYonet:Report:SpendingChange:{(string.IsNullOrEmpty(Period) ? "current" : Period)}-{StartDay}-{Comparison}-{CurrencyId}-{Top}";
    }
}
