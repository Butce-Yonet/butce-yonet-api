using ButceYonet.Application.Domain.Enums;
using DotBoil.Entities;

namespace ButceYonet.Application.Domain.Entities;

/// <summary>Rapor tablosuyla işlem tablosu arasında bulunan tek bir bucket farkı. Bkz. docs/report-consistency-check.md › 6.2.</summary>
public class ReportConsistencyIssue : BaseEntity
{
    public int RunId { get; set; }
    public int UserId { get; set; }
    public ReportKind ReportKind { get; set; }
    public int NotebookV2Id { get; set; }

    /// <summary>Sadece Categorized.</summary>
    public int? UserLabelId { get; set; }
    public TransactionTypes TransactionType { get; set; }
    public int CurrencyId { get; set; }
    public DateTime Term { get; set; }
    public decimal ExpectedAmount { get; set; }
    public decimal ActualAmount { get; set; }

    /// <summary>Bucket'taki rapor satırı sayısı. 1'den büyükse mükerrer satır var.</summary>
    public int ActualRowCount { get; set; }
    public bool Repaired { get; set; }

    public virtual ReportConsistencyRun Run { get; set; }
}
