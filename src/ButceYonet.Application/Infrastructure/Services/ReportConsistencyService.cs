using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Infrastructure.Data;

namespace ButceYonet.Application.Infrastructure.Services;

public class ReportConsistencyService : IReportConsistencyService
{
    private readonly ButceYonetDbContext _context;
    private readonly IReportConsistencyChecker _checker;
    private readonly IReportRepairService _repairService;

    public ReportConsistencyService(ButceYonetDbContext context, IReportConsistencyChecker checker, IReportRepairService repairService)
    {
        _context = context;
        _checker = checker;
        _repairService = repairService;
    }

    public async Task<ReportUserOutcome> ProcessUserAsync(int runId, int userId, bool repair, int maxRepairBuckets, CancellationToken cancellationToken = default)
    {
        var check = await _checker.CheckAsync(userId, cancellationToken);
        if (check.IsInFlight)
            return ReportUserOutcome.Skipped;

        var mismatches = check.Diff.Mismatches;
        var limitExceeded = mismatches.Count > maxRepairBuckets;
        var repaired = false;

        if (repair && check.HasMismatch && !limitExceeded)
        {
            repaired = await _repairService.RepairAsync(userId, check, cancellationToken);

            // Onarım anında yeni işlem geldiyse (bölüm 8) kontrol de geçersiz sayılır; ertesi tur tekrar bakar.
            if (!repaired)
                return ReportUserOutcome.Skipped;
        }

        if (check.HasMismatch)
        {
            _context.ReportConsistencyIssues.AddRange(mismatches.Select(m => new ReportConsistencyIssue
            {
                RunId = runId,
                UserId = userId,
                ReportKind = m.Key.Kind,
                NotebookV2Id = m.Key.NotebookV2Id,
                UserLabelId = m.Key.UserLabelId,
                TransactionType = m.Key.TransactionType,
                CurrencyId = m.Key.CurrencyId,
                Term = m.Key.Term,
                ExpectedAmount = m.ExpectedAmount,
                ActualAmount = m.ActualAmount,
                ActualRowCount = m.ActualRowCount,
                Repaired = repaired
            }));

            await _context.SaveChangesAsync(cancellationToken);
            _context.ChangeTracker.Clear();
        }

        return new ReportUserOutcome(
            InFlight: false,
            CheckedBucketCount: check.Diff.CheckedBucketCount,
            MismatchedBucketCount: mismatches.Count,
            RepairedBucketCount: repaired ? mismatches.Count : 0,
            DuplicateBucketCount: check.Diff.DuplicateBucketCount,
            TotalAbsoluteDiff: mismatches.Sum(m => m.AbsoluteDiff),
            LimitExceeded: limitExceeded);
    }
}
