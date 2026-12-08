using ButceYonet.Application.Application.ReportConsistency;

namespace ButceYonet.Application.Application.Interfaces;

public interface IReportConsistencyChecker
{
    /// <summary>
    /// Kullanıcının rapor tablolarını işlemlerinden hesaplanan beklenen toplamlarla karşılaştırır.
    /// Son 15 dakikada işlemi değişen kullanıcı için <see cref="ReportUserCheck.InFlight"/> döner.
    /// </summary>
    Task<ReportUserCheck> CheckAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Kullanıcının son 15 dakikada oluşturulan, güncellenen ya da silinen işlemi var mı.</summary>
    Task<bool> HasRecentActivityAsync(int userId, CancellationToken cancellationToken = default);
}

public interface IReportRepairService
{
    /// <summary>
    /// Farklı çıkan (defter, gün) çiftlerinin rapor satırlarını beklenen değerlerle yeniden yazar.
    /// Onarım anında kullanıcının yeni işlemi varsa hiçbir şey yapmaz ve false döner.
    /// Bütçe sinyali üretmez; kullanıcının rapor önbelleğini geçersiz kılar.
    /// </summary>
    Task<bool> RepairAsync(int userId, ReportUserCheck check, CancellationToken cancellationToken = default);
}

public interface IReportConsistencyService
{
    /// <summary>
    /// Kullanıcıyı kontrol eder, istenirse ve fark sayısı <paramref name="maxRepairBuckets"/>'ı aşmıyorsa onarır,
    /// farkları <paramref name="runId"/> turuna issue olarak yazar.
    /// </summary>
    Task<ReportUserOutcome> ProcessUserAsync(int runId, int userId, bool repair, int maxRepairBuckets, CancellationToken cancellationToken = default);
}

public sealed record ReportUserOutcome(
    bool InFlight,
    int CheckedBucketCount,
    int MismatchedBucketCount,
    int RepairedBucketCount,
    int DuplicateBucketCount,
    decimal TotalAbsoluteDiff,
    bool LimitExceeded)
{
    public static readonly ReportUserOutcome Skipped = new(true, 0, 0, 0, 0, 0m, false);
}
