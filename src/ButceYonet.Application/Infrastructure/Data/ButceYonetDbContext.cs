using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Infrastructure.Configuration;
using DotBoil.EFCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ButceYonet.Application.Infrastructure.Data;

public class ButceYonetDbContext : EFCoreDbContext
{
    public DbSet<Currency> Currencies { get; set; }
    public DbSet<Plan> Plans { get; set; }
    public DbSet<PlanFeature> PlanFeatures { get; set; }
    public DbSet<UserPlan> UserPlans { get; set; }
    public DbSet<DefaultLabel> DefaultLabels { get; set; }
    public DbSet<NonCategorizedTransactionReport> NonCategorizedTransactionReports { get; set; }
    public DbSet<RecurringTransaction> RecurringTransactions { get; set; }
    public DbSet<UserLabel> UserLabels { get; set; }
    public DbSet<TransactionLabelV2> TransactionLabelsV2 { get; set; }
    public DbSet<TransactionV2> TransactionsV2 { get; set; }
    public DbSet<CategorizedTransactionReportV2> CategorizedTransactionReportsV2 { get; set; }
    public DbSet<NotebookV2> NotebookV2s { get; set; }
    public DbSet<EngagementSignal> EngagementSignals { get; set; }
    public DbSet<YearInReview> YearInReviews { get; set; }
    public DbSet<ReportConsistencyRun> ReportConsistencyRuns { get; set; }
    public DbSet<ReportConsistencyIssue> ReportConsistencyIssues { get; set; }
    public DbSet<FinancialHealthScore> FinancialHealthScores { get; set; }

    public ButceYonetDbContext(IServiceProvider serviceProvider) : base(serviceProvider)
    {
    }

    protected override void ConfigureDatabaseProvider(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);

        using var scope = _serviceProvider.CreateScope();
        var butceYonetConfiguration = scope.ServiceProvider.GetRequiredService<ButceYonetConfiguration>();
        
        optionsBuilder.UseMySQL(butceYonetConfiguration.MainConnectionString);
    }
}