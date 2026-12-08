using DotBoil.Configuration;

namespace ButceYonet.Application.Infrastructure.Configuration;

/// <summary>appsettings "Wrapped" bölümü. Bkz. docs/wrapped.md › Konfigürasyon.</summary>
public class WrappedOptions : IOptions
{
    public string Key => "Wrapped";

    /// <summary>Test override: doluysa pencere kontrolü atlanır, sadece UserIds için üretilir, bildirim fazı çalışmaz. Prod'da null.</summary>
    public int? ForceYear { get; set; }

    public List<int> UserIds { get; set; } = new();

    public int MinTransactions { get; set; } = 30;

    public int MinActiveMonths { get; set; } = 3;

    public int NotificationsPerHour { get; set; } = 1500;

    /// <summary>Paylaşım linkinin kökü, örn. https://app.butceyonet.com → {PublicBaseUrl}/wrapped/{token}</summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    /// <summary>FOODIE personası için etiket adları (varsayılan etiketlerden kopyalanan isimler).</summary>
    public List<string> FoodLabelNames { get; set; } = new() { "Yeme-İçme", "Yeme İçme" };

    /// <summary>TRAVELER personası için etiket adları.</summary>
    public List<string> TravelLabelNames { get; set; } = new() { "Seyahat" };
}
