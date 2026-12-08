namespace ButceYonet.Application.Domain.Enums;

/// <summary>Bkz. docs/report-consistency-check.md › 6.1.</summary>
public enum ReportConsistencyMode
{
    /// <summary>Farklar sadece kaydedilir, rapor tablolarına dokunulmaz.</summary>
    ReportOnly = 1,

    /// <summary>Farklı çıkan günler yeniden yazılır.</summary>
    AutoRepair = 2,

    /// <summary>Kullanıcının kendisinin başlattığı yeniden hesaplama (POST /api/reports/recalculate). Her zaman onarır.</summary>
    UserTriggered = 3
}
