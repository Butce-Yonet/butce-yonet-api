using ButceYonet.Application.Domain.Enums;
using DotBoil.Entities;

namespace ButceYonet.Application.Domain.Entities;

/// <summary>Rapor tutarlılık kontrolünün bir turu. Bkz. docs/report-consistency-check.md › 6.1.</summary>
public class ReportConsistencyRun : BaseEntity
{
    /// <summary>Yerel saat (AppTime).</summary>
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public ReportConsistencyMode Mode { get; set; }
    public int CheckedUserCount { get; set; }

    /// <summary>Son 15 dakikada işlemi değiştiği için atlanan kullanıcılar (bölüm 5).</summary>
    public int SkippedUserCount { get; set; }
    public int MismatchedUserCount { get; set; }
    public int MismatchedBucketCount { get; set; }
    public int RepairedBucketCount { get; set; }

    /// <summary>Toplamı doğru olsa da birden fazla rapor satırı olan bucket sayısı (bölüm 2 madde 4).</summary>
    public int DuplicateBucketCount { get; set; }

    /// <summary>Tüm farkların mutlak toplamı. Para birimleri karışık; sadece eğilim için.</summary>
    public decimal TotalAbsoluteDiff { get; set; }
    public int FailedUserCount { get; set; }

    public virtual ICollection<ReportConsistencyIssue> Issues { get; set; } = new List<ReportConsistencyIssue>();
}
