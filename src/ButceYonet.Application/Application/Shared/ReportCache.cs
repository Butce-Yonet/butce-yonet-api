using DotBoil.Caching;

namespace ButceYonet.Application.Application.Shared;

/// <summary>
/// Rapor sorgularının önbellek anahtarları. Her kullanıcının bir "rapor versiyonu" vardır; rapor tabloları
/// (NonCategorized / CategorizedTransactionReport) o kullanıcı için her güncellendiğinde versiyon değişir.
/// Versiyon anahtarın parçası olduğu için eski sonuçlar bir daha okunmaz ve kendi TTL'leriyle düşer;
/// böylece yeni işlemler raporlara hemen yansır, okumalar yine önbellekten gelir.
/// </summary>
public static class ReportCache
{
    private static string VersionKey(int userId) => $"DotBoil:ButceYonet:Report:Version:{userId}";

    public static async Task<string> KeyAsync(ICache cache, string requestKey, int userId)
    {
        var version = await cache.GetOrSetAsync(VersionKey(userId), () => Task.FromResult(NewVersion()));
        return $"{requestKey}:{userId}:v{version}";
    }

    public static Task InvalidateAsync(ICache cache, int userId)
    {
        return cache.SetAsync(VersionKey(userId), NewVersion());
    }

    private static string NewVersion() => DateTime.UtcNow.Ticks.ToString();
}
