using ButceYonet.Application.Domain.Entities;
using DotBoil.EFCore;
using DotBoil.EFCore.Attributes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ButceYonet.Application.Infrastructure.Data.EntityTypeConfiguration;

[DotBoilEntityTypeConfiguration(typeof(ButceYonetDbContext))]
public class ReportConsistencyRunEntityTypeConfiguration : EFCoreEntityTypeConfiguration<ReportConsistencyRun>
{
    public override void ConfigureDotBoilEntity(EntityTypeBuilder<ReportConsistencyRun> builder)
    {
        builder
            .Property(p => p.TotalAbsoluteDiff)
            .HasPrecision(18, 2);

        // Günlük tur kontrolü ve saklama temizliği StartedAt üzerinden sorgular.
        builder
            .HasIndex(p => p.StartedAt);

        builder
            .ToTable("ReportConsistencyRuns");
    }
}
