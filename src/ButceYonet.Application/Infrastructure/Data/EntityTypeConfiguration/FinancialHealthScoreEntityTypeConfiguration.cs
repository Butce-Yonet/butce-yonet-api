using ButceYonet.Application.Domain.Entities;
using DotBoil.EFCore;
using DotBoil.EFCore.Attributes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ButceYonet.Application.Infrastructure.Data.EntityTypeConfiguration;

[DotBoilEntityTypeConfiguration(typeof(ButceYonetDbContext))]
public class FinancialHealthScoreEntityTypeConfiguration : EFCoreEntityTypeConfiguration<FinancialHealthScore>
{
    public override void ConfigureDotBoilEntity(EntityTypeBuilder<FinancialHealthScore> builder)
    {
        builder
            .Property(p => p.Band)
            .HasMaxLength(16);

        builder
            .Property(p => p.ComponentsJson)
            .IsRequired()
            .HasColumnType("longtext");

        builder
            .Property(p => p.ActionsJson)
            .IsRequired()
            .HasColumnType("longtext");

        builder
            .HasOne(p => p.Currency)
            .WithMany()
            .HasForeignKey(p => p.CurrencyId)
            .OnDelete(DeleteBehavior.NoAction);

        // Idempotency: job çökse ya da iki kez çalışsa da aynı ay için ikinci satır yazılamaz.
        builder
            .HasIndex(p => new { p.UserId, p.Period })
            .IsUnique();

        // Bildirim dalgası: WHERE Period = ? AND Status = Scored AND NotifiedAt IS NULL
        builder
            .HasIndex(p => new { p.Period, p.Status, p.NotifiedAt });

        builder
            .ToTable("FinancialHealthScores");
    }
}
