using ButceYonet.Application.Domain.Enums;

namespace ButceYonet.Application.Application.ReportConsistency;

/// <summary>
/// İşlem listesinden rapor tablolarında olması gereken bucket'ları üretir. Gece kontrolü, onarım ve
/// Recalculate* job'ları aynı kuralı buradan alır. Bkz. docs/report-consistency-check.md › 5.
///
/// Kural: sadece IsMatched işlemler sayılır (çağıran silinmiş işlemleri vermez).
///  - NonCategorized: (defter, tür, para birimi, gün) başına Σ Amount
///  - Categorized: aynı anahtar + etiket; işlem her silinmemiş etiketi için bir kez sayılır
/// </summary>
public static class ReportExpectationBuilder
{
    public static Dictionary<ReportBucketKey, decimal> Build(IEnumerable<ReportSourceTransaction> transactions)
    {
        var buckets = new Dictionary<ReportBucketKey, decimal>();

        foreach (var t in transactions)
        {
            if (!t.IsMatched)
                continue;

            var term = t.TransactionDate.Date;

            Add(buckets, new ReportBucketKey(ReportKind.NonCategorized, t.NotebookV2Id, null, t.TransactionType, t.CurrencyId, term), t.Amount);

            foreach (var labelId in t.LabelIds)
                Add(buckets, new ReportBucketKey(ReportKind.Categorized, t.NotebookV2Id, labelId, t.TransactionType, t.CurrencyId, term), t.Amount);
        }

        return buckets;
    }

    private static void Add(Dictionary<ReportBucketKey, decimal> buckets, ReportBucketKey key, decimal amount)
    {
        buckets[key] = buckets.TryGetValue(key, out var current) ? current + amount : amount;
    }
}
