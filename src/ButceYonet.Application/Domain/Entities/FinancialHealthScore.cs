using ButceYonet.Application.Domain.Enums;
using DotBoil.Entities;

namespace ButceYonet.Application.Domain.Entities;

/// <summary>
/// Bir kullanıcının bir ay için finansal sağlık skoru. Ayda bir hesaplanır ve dondurulur; geçmiş skorlar
/// yeniden hesaplanmaz. Bkz. docs/financial-health-score.md › 6.
/// </summary>
public class FinancialHealthScore : BaseEntity
{
    public int UserId { get; set; }

    /// <summary>Değerlendirilen ayın ilk günü (takvim tarihi).</summary>
    public DateTime Period { get; set; }

    /// <summary>Ana para birimi. Pencerede hiç işlem yoksa null.</summary>
    public int? CurrencyId { get; set; }
    public FinancialHealthStatus Status { get; set; }

    /// <summary>0-100; InsufficientData'da null.</summary>
    public int? Score { get; set; }

    /// <summary>AT_RISK, DEVELOPING, GOOD, EXCELLENT; InsufficientData'da null.</summary>
    public string? Band { get; set; }
    public string ComponentsJson { get; set; } = "[]";
    public string ActionsJson { get; set; } = "[]";
    public int CalculationVersion { get; set; }

    /// <summary>UTC.</summary>
    public DateTime CalculatedAt { get; set; }
    public DateTime? NotifiedAt { get; set; }
    public DateTime? ViewedAt { get; set; }

    public virtual Currency? Currency { get; set; }
}
