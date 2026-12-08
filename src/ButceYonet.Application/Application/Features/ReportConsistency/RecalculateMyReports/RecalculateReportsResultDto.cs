namespace ButceYonet.Application.Application.Features.ReportConsistency.RecalculateMyReports;

public class RecalculateReportsResultDto
{
    /// <summary>Kontrol edilen gün/etiket/para birimi kombinasyonu.</summary>
    public int CheckedBucketCount { get; set; }

    /// <summary>Farklı çıkan.</summary>
    public int MismatchedBucketCount { get; set; }

    /// <summary>Düzeltilen.</summary>
    public int RepairedBucketCount { get; set; }

    /// <summary>Fark çok büyük; otomatik düzeltilmedi, destek inceleyecek.</summary>
    public bool LimitExceeded { get; set; }
}
