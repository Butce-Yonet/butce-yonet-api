using ButceYonet.Application.Application.Shared.Dtos;

namespace ButceYonet.Application.Application.FinancialHealth;

/// <summary>Önceki ayla karşılaştırma. Saklanmaz, okuma anında hesaplanır. Bkz. docs/financial-health-score.md › 7.4.</summary>
public static class FinancialHealthTrend
{
    /// <summary>
    /// Her iki ayda da kullanılabilir bileşenler arasında puanı en çok değişen. Hiçbiri değişmediyse null.
    /// Eşitlikte bileşen sırası (ağırlık sırası) belirler.
    /// </summary>
    public static FinancialHealthTopMoverDto? TopMover(
        IEnumerable<FinancialHealthComponentDto> current,
        IEnumerable<FinancialHealthComponentDto> previous)
    {
        var previousByCode = previous
            .Where(c => c.Available && c.Score.HasValue)
            .GroupBy(c => c.Code)
            .ToDictionary(g => g.Key, g => g.First().Score!.Value);

        return current
            .Where(c => c.Available && c.Score.HasValue && previousByCode.ContainsKey(c.Code))
            .Select(c => new FinancialHealthTopMoverDto { Code = c.Code, Change = c.Score!.Value - previousByCode[c.Code] })
            .Where(m => m.Change != 0)
            .OrderByDescending(m => Math.Abs(m.Change))
            .FirstOrDefault();
    }
}
