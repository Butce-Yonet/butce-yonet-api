using ButceYonet.Application.Domain.Entities;
using DotBoil.EFCore;
using DotBoil.EFCore.Attributes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ButceYonet.Application.Infrastructure.Data.EntityTypeConfiguration;

[DotBoilEntityTypeConfiguration(typeof(ButceYonetDbContext))]
public class ReportConsistencyIssueEntityTypeConfiguration : EFCoreEntityTypeConfiguration<ReportConsistencyIssue>
{
    public override void ConfigureDotBoilEntity(EntityTypeBuilder<ReportConsistencyIssue> builder)
    {
        builder
            .Property(p => p.ExpectedAmount)
            .HasPrecision(18, 2);

        builder
            .Property(p => p.ActualAmount)
            .HasPrecision(18, 2);

        builder
            .HasOne(p => p.Run)
            .WithMany(r => r.Issues)
            .HasForeignKey(p => p.RunId)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasIndex(p => new { p.UserId, p.Term });

        builder
            .ToTable("ReportConsistencyIssues");
    }
}
