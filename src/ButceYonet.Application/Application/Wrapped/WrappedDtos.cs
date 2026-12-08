using System.Text.Json;

namespace ButceYonet.Application.Application.Wrapped;

public static class WrappedStatuses
{
    public const string Ready = "ready";
    public const string NotEligible = "notEligible";
    public const string NotReady = "notReady";
}

public class WrappedDto
{
    public int Year { get; set; }
    public string Status { get; set; }
    public int Version { get; set; }
    public WrappedCurrencyDto? Currency { get; set; }
    public string? Persona { get; set; }

    /// <summary>UTC</summary>
    public DateTime? GeneratedAt { get; set; }

    public bool IsShared { get; set; }

    /// <summary>ready dışında boş. Data, kart tipine özel JSON nesnesidir.</summary>
    public List<WrappedCardDto> Cards { get; set; } = new();
}

public class WrappedCurrencyDto
{
    public int Id { get; set; }
    public string Code { get; set; }
    public string Symbol { get; set; }
}

public class WrappedCardDto
{
    public string Type { get; set; }
    public JsonElement Data { get; set; }
}

public class WrappedShareDto
{
    public string Token { get; set; }
    public string Url { get; set; }
}

/// <summary>
/// Public paylaşım yanıtı. Bilinçli olarak sadece persona, oranlar ve sayılar döner: tutar, işlem/etiket adı ve
/// kullanıcı bilgisi asla dönmez (docs/wrapped.md › Paylaşım ve gizlilik).
/// </summary>
public class SharedWrappedDto
{
    public int Year { get; set; }
    public string Persona { get; set; }
    public decimal? SavingsRate { get; set; }

    /// <summary>İlk etiketlerin gider payları, büyükten küçüğe (etiket adı yok).</summary>
    public List<decimal> TopLabelShares { get; set; } = new();

    public int? TransactionCount { get; set; }
    public int? LongestStreak { get; set; }
    public int? ActiveDays { get; set; }
    public int? GoalsCompleted { get; set; }
}
