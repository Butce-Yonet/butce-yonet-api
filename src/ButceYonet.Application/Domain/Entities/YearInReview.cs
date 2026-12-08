using DotBoil.Entities;

namespace ButceYonet.Application.Domain.Entities;

/// <summary>
/// Kullanıcının yıllık özeti (Wrapped). WrappedGenerationJob tarafından bir kez üretilip dondurulur;
/// API yalnızca bu snapshot'ı okur. (UserId, Year) unique'tir. Bkz. docs/wrapped.md.
/// </summary>
public class YearInReview : BaseEntity
{
    public int UserId { get; set; }
    public int Year { get; set; }

    /// <summary>Özetin hesaplandığı ana para birimi (yıl içinde en çok işlem yapılan). Uygun olmayan kullanıcıda null.</summary>
    public int? CurrencyId { get; set; }

    /// <summary>Eşik altıysa false; bu durumda PayloadJson boş liste ("[]") ve Persona null'dır.</summary>
    public bool IsEligible { get; set; }

    public string? Persona { get; set; }

    /// <summary>Kart listesi (camelCase JSON).</summary>
    public string PayloadJson { get; set; }

    /// <summary>Hesaplama mantığının sürümü; WrappedVersion.Current'tan eskiyse yeniden hesaplanır.</summary>
    public int Version { get; set; }

    /// <summary>UTC</summary>
    public DateTime GeneratedAt { get; set; }

    /// <summary>UTC. Bildirim sinyali üretildiğinde set edilir.</summary>
    public DateTime? NotifiedAt { get; set; }

    /// <summary>UTC. Kullanıcı özeti ilk açtığında set edilir.</summary>
    public DateTime? ViewedAt { get; set; }

    /// <summary>Public paylaşım linki; null = paylaşılmadı.</summary>
    public string? ShareToken { get; set; }

    public virtual Currency? Currency { get; set; }
}
