namespace ButceYonet.Application.Application.ReportConsistency;

/// <summary>Bir kullanıcının kontrol sonucu.</summary>
public sealed class ReportUserCheck
{
    public static readonly ReportUserCheck InFlight = new() { IsInFlight = true };

    /// <summary>Kullanıcının son 15 dakikada değişen işlemi var; kontrol yapılmadı.</summary>
    public bool IsInFlight { get; init; }

    public IReadOnlyDictionary<ReportBucketKey, decimal> Expected { get; init; } = new Dictionary<ReportBucketKey, decimal>();
    public ReportDiffResult Diff { get; init; } = new(Array.Empty<ReportBucketDiff>(), 0, 0);

    public bool HasMismatch => Diff.Mismatches.Count > 0;
}
