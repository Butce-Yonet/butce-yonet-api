namespace ButceYonet.Application.Application.ReportConsistency;

/// <summary>
/// Beklenen bucket'ları rapor tablolarındaki satırlarla karşılaştırır. Saf; DB'ye dokunmaz.
/// Bkz. docs/report-consistency-check.md › 5.
/// </summary>
public static class ReportDiffCalculator
{
    /// <summary>Bu değerin altındaki farklar yuvarlama kabul edilir.</summary>
    public const decimal Tolerance = 0.01m;

    public static ReportDiffResult Compare(
        IReadOnlyDictionary<ReportBucketKey, decimal> expected,
        IEnumerable<ReportActualRow> actualRows)
    {
        // Aynı bucket için birden fazla satır olabilir (unique index yok); okuma tarafı topladığı için burada da toplanır.
        var actual = actualRows
            .GroupBy(r => r.Key with { Term = r.Key.Term.Date })
            .ToDictionary(g => g.Key, g => (Amount: g.Sum(r => r.Amount), Count: g.Count()));

        var mismatches = new List<ReportBucketDiff>();
        var duplicateCount = 0;

        foreach (var key in expected.Keys.Union(actual.Keys))
        {
            var expectedAmount = expected.TryGetValue(key, out var e) ? e : 0m;
            var (actualAmount, rowCount) = actual.TryGetValue(key, out var a) ? a : (0m, 0);

            if (Math.Abs(expectedAmount - actualAmount) > Tolerance)
                mismatches.Add(new ReportBucketDiff(key, expectedAmount, actualAmount, rowCount));
            else if (rowCount > 1)
                duplicateCount++;
        }

        var checkedCount = expected.Count + actual.Keys.Count(k => !expected.ContainsKey(k));

        return new ReportDiffResult(
            mismatches
                .OrderBy(m => m.Key.Term)
                .ThenBy(m => m.Key.NotebookV2Id)
                .ThenBy(m => m.Key.Kind)
                .ToList(),
            checkedCount,
            duplicateCount);
    }
}
