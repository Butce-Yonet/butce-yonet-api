using ButceYonet.Application.Application.ReportConsistency;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Infrastructure.Data;
using DotBoil.EFCore;
using DotBoil.Parameter;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ButceYonet.Application.Infrastructure.Jobs;

public class RecalculateCategorizedTransactionReport : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;

    public RecalculateCategorizedTransactionReport(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var scope = _serviceProvider.CreateScope();
        var sp = scope.ServiceProvider;

        var parameterManager = sp.GetRequiredService<IParameterManager>();
        var isActive = await parameterManager.GetParameterValue<bool>(nameof(RecalculateCategorizedTransactionReport), "IsActive");

        if (!isActive)
            return;

        var termStart = await parameterManager.GetParameterValue<DateTime>(nameof(RecalculateCategorizedTransactionReport), "TermStart");
        var termEnd = await parameterManager.GetParameterValue<DateTime>(nameof(RecalculateCategorizedTransactionReport), "TermEnd");

        var reportRepository = sp.GetRequiredService<IRepository<CategorizedTransactionReportV2, ButceYonetDbContext>>();
        var transactionRepository = sp.GetRequiredService<IRepository<TransactionV2, ButceYonetDbContext>>();

        var existingReports = await reportRepository
            .GetAll()
            .Where(r => r.Term >= termStart && r.Term <= termEnd)
            .ToListAsync(stoppingToken);

        reportRepository.RemoveRange(existingReports);
        await reportRepository.SaveChangesAsync();

        var transactions = await transactionRepository
            .GetAll()
            .Where(t =>
                t.IsMatched &&
                t.TransactionDate >= termStart &&
                t.TransactionDate <= termEnd)
            .Include(t => t.TransactionLabelsV2)
            .ToListAsync(stoppingToken);

        // Beklenen satırlar gece tutarlılık kontrolüyle aynı kuraldan gelir (ReportExpectationBuilder).
        var expected = ReportExpectationBuilder.Build(transactions.Select(t => new ReportSourceTransaction(
            t.NotebookV2Id,
            t.TransactionType,
            t.CurrencyId,
            t.TransactionDate,
            t.Amount,
            t.IsMatched,
            t.TransactionLabelsV2.Where(l => !l.IsDeleted).Select(l => l.UserLabelId).ToList())));

        foreach (var (key, amount) in expected.Where(e => e.Key.Kind == ReportKind.Categorized))
        {
            await reportRepository.AddAsync(new CategorizedTransactionReportV2
            {
                NotebookV2Id = key.NotebookV2Id,
                UserLabelId = key.UserLabelId!.Value,
                TransactionType = key.TransactionType,
                CurrencyId = key.CurrencyId,
                Term = key.Term,
                Amount = amount
            });
        }

        await reportRepository.SaveChangesAsync();
    }
}
