using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.ReportConsistency;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ButceYonet.Application.Infrastructure.Services;

/// <summary>Bkz. docs/report-consistency-check.md › 5, 7.</summary>
public class ReportConsistencyChecker : IReportConsistencyChecker
{
    /// <summary>Consumer'ı henüz çalışmamış olabilecek işlemler için bekleme süresi.</summary>
    public static readonly TimeSpan InFlightWindow = TimeSpan.FromMinutes(15);

    private readonly ButceYonetDbContext _context;

    public ReportConsistencyChecker(ButceYonetDbContext context)
    {
        _context = context;
    }

    public async Task<ReportUserCheck> CheckAsync(int userId, CancellationToken cancellationToken = default)
    {
        if (await HasRecentActivityAsync(userId, cancellationToken))
            return ReportUserCheck.InFlight;

        var transactions = await _context.TransactionsV2
            .AsNoTracking()
            .Where(t => !t.IsDeleted && t.IsMatched && t.NotebookV2.UserId == userId)
            .Select(t => new { t.Id, t.NotebookV2Id, t.TransactionType, t.CurrencyId, t.TransactionDate, t.Amount, t.IsMatched })
            .ToListAsync(cancellationToken);

        var labels = await _context.Set<Domain.Entities.TransactionLabelV2>()
            .AsNoTracking()
            .Where(l => !l.IsDeleted &&
                        !l.TransactionV2.IsDeleted &&
                        l.TransactionV2.IsMatched &&
                        l.TransactionV2.NotebookV2.UserId == userId)
            .Select(l => new { l.TransactionV2Id, l.UserLabelId })
            .ToListAsync(cancellationToken);

        var labelsByTransaction = labels
            .GroupBy(l => l.TransactionV2Id)
            .ToDictionary(g => g.Key, g => (IReadOnlyCollection<int>)g.Select(l => l.UserLabelId).ToList());

        var expected = ReportExpectationBuilder.Build(transactions.Select(t => new ReportSourceTransaction(
            t.NotebookV2Id,
            t.TransactionType,
            t.CurrencyId,
            t.TransactionDate,
            t.Amount,
            t.IsMatched,
            labelsByTransaction.TryGetValue(t.Id, out var ids) ? ids : Array.Empty<int>())));

        var nonCategorized = await _context.NonCategorizedTransactionReports
            .AsNoTracking()
            .Where(r => !r.IsDeleted && r.NotebookV2.UserId == userId)
            .Select(r => new { r.NotebookV2Id, r.TransactionType, r.CurrencyId, r.Term, r.Amount })
            .ToListAsync(cancellationToken);

        var categorized = await _context.CategorizedTransactionReportsV2
            .AsNoTracking()
            .Where(r => !r.IsDeleted && r.NotebookV2.UserId == userId)
            .Select(r => new { r.NotebookV2Id, r.UserLabelId, r.TransactionType, r.CurrencyId, r.Term, r.Amount })
            .ToListAsync(cancellationToken);

        var actual = nonCategorized
            .Select(r => new ReportActualRow(
                new ReportBucketKey(ReportKind.NonCategorized, r.NotebookV2Id, null, r.TransactionType, r.CurrencyId, r.Term.Date), r.Amount))
            .Concat(categorized.Select(r => new ReportActualRow(
                new ReportBucketKey(ReportKind.Categorized, r.NotebookV2Id, r.UserLabelId, r.TransactionType, r.CurrencyId, r.Term.Date), r.Amount)));

        return new ReportUserCheck
        {
            Expected = expected,
            Diff = ReportDiffCalculator.Compare(expected, actual)
        };
    }

    public Task<bool> HasRecentActivityAsync(int userId, CancellationToken cancellationToken = default)
    {
        // AuditInterceptor CreateTime/UpdateTime'ı DateTime.Now ile yazıyor; karşılaştırma aynı saatle yapılır.
        // DbSet'te soft-delete filtresi yok: silinen işlemler de (UpdateTime) sayılır.
        var since = DateTime.Now - InFlightWindow;

        return _context.TransactionsV2
            .AsNoTracking()
            .AnyAsync(t => t.NotebookV2.UserId == userId && (t.CreateTime >= since || t.UpdateTime >= since), cancellationToken);
    }
}
