using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.ReportConsistency;
using ButceYonet.Application.Application.Shared;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Infrastructure.Data;
using DotBoil.Caching;
using Microsoft.EntityFrameworkCore;

namespace ButceYonet.Application.Infrastructure.Services;

/// <summary>Bkz. docs/report-consistency-check.md › 8.</summary>
public class ReportRepairService : IReportRepairService
{
    private readonly ButceYonetDbContext _context;
    private readonly IReportConsistencyChecker _checker;
    private readonly ICache _cache;

    public ReportRepairService(ButceYonetDbContext context, IReportConsistencyChecker checker, ICache cache)
    {
        _context = context;
        _checker = checker;
        _cache = cache;
    }

    public async Task<bool> RepairAsync(int userId, ReportUserCheck check, CancellationToken cancellationToken = default)
    {
        if (check.IsInFlight || !check.HasMismatch)
            return false;

        // Kontrolle onarım arasında yeni bir işlem geldiyse onun consumer'ının delta'sı kaybolabilir; bu gece atla.
        if (await _checker.HasRecentActivityAsync(userId, cancellationToken))
            return false;

        var days = check.Diff.Mismatches
            .Select(m => (m.Key.NotebookV2Id, Term: m.Key.Term.Date))
            .Distinct()
            .ToList();

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        foreach (var (notebookId, term) in days)
        {
            var next = term.AddDays(1);

            // Rapor satırları türetilmiş veri; o güne ait satırlar (mükerrerler ve soft-delete edilmişler dahil) kalıcı silinir.
            await _context.NonCategorizedTransactionReports
                .Where(r => r.NotebookV2Id == notebookId && r.Term >= term && r.Term < next)
                .ExecuteDeleteAsync(cancellationToken);

            await _context.CategorizedTransactionReportsV2
                .Where(r => r.NotebookV2Id == notebookId && r.Term >= term && r.Term < next)
                .ExecuteDeleteAsync(cancellationToken);

            foreach (var (key, amount) in check.Expected.Where(e => e.Key.NotebookV2Id == notebookId && e.Key.Term == term))
            {
                if (key.Kind == ReportKind.NonCategorized)
                {
                    _context.NonCategorizedTransactionReports.Add(new NonCategorizedTransactionReport
                    {
                        NotebookV2Id = key.NotebookV2Id,
                        TransactionType = key.TransactionType,
                        CurrencyId = key.CurrencyId,
                        Term = key.Term,
                        Amount = amount
                    });
                }
                else
                {
                    _context.CategorizedTransactionReportsV2.Add(new CategorizedTransactionReportV2
                    {
                        NotebookV2Id = key.NotebookV2Id,
                        UserLabelId = key.UserLabelId!.Value,
                        TransactionType = key.TransactionType,
                        CurrencyId = key.CurrencyId,
                        Term = key.Term,
                        Amount = amount
                    });
                }
            }
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        _context.ChangeTracker.Clear();

        // Bütçe sinyali bilerek üretilmez (bölüm 8). Sadece rapor önbelleği yenilenir.
        await ReportCache.InvalidateAsync(_cache, userId);
        return true;
    }
}
