using ButceYonet.Application.Domain.Enums;

namespace ButceYonet.Application.Application.ReportConsistency;

/// <summary>
/// Rapor tablolarındaki bir satırın anahtarı. NonCategorized için UserLabelId null'dır.
/// Term her zaman gün başıdır (TransactionDate.Date).
/// </summary>
public readonly record struct ReportBucketKey(
    ReportKind Kind,
    int NotebookV2Id,
    int? UserLabelId,
    TransactionTypes TransactionType,
    int CurrencyId,
    DateTime Term);

/// <summary>Beklenen toplamın hesaplandığı işlem. Etiketler silinmemiş olanlardır.</summary>
public sealed record ReportSourceTransaction(
    int NotebookV2Id,
    TransactionTypes TransactionType,
    int CurrencyId,
    DateTime TransactionDate,
    decimal Amount,
    bool IsMatched,
    IReadOnlyCollection<int> LabelIds);

/// <summary>Rapor tablosundaki gerçek bir satır.</summary>
public sealed record ReportActualRow(ReportBucketKey Key, decimal Amount);

/// <summary>Beklenen ile gerçeğin bir bucket'taki karşılaştırması.</summary>
public sealed record ReportBucketDiff(ReportBucketKey Key, decimal ExpectedAmount, decimal ActualAmount, int ActualRowCount)
{
    public decimal AbsoluteDiff => Math.Abs(ExpectedAmount - ActualAmount);
}

public sealed record ReportDiffResult(
    IReadOnlyList<ReportBucketDiff> Mismatches,
    int CheckedBucketCount,
    int DuplicateBucketCount);
