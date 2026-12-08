using ButceYonet.Application.Domain.Entities;
using DotBoil.EFCore;
using DotBoil.EFCore.Attributes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ButceYonet.Application.Infrastructure.Data.EntityTypeConfiguration;

[DotBoilEntityTypeConfiguration(typeof(ButceYonetDbContext))]
public class YearInReviewEntityTypeConfiguration : EFCoreEntityTypeConfiguration<YearInReview>
{
    public override void ConfigureDotBoilEntity(EntityTypeBuilder<YearInReview> builder)
    {
        builder
            .Property(p => p.UserId)
            .IsRequired();

        builder
            .Property(p => p.Year)
            .IsRequired();

        builder
            .Property(p => p.Persona)
            .HasMaxLength(32);

        builder
            .Property(p => p.PayloadJson)
            .IsRequired()
            .HasColumnType("longtext");

        builder
            .Property(p => p.ShareToken)
            .HasMaxLength(32);

        builder
            .HasOne(p => p.Currency)
            .WithMany()
            .HasForeignKey(p => p.CurrencyId)
            .OnDelete(DeleteBehavior.NoAction);

        // Idempotency: job çökse ya da iki kez çalışsa da aynı yıl için ikinci satır yazılamaz.
        builder
            .HasIndex(p => new { p.UserId, p.Year })
            .IsUnique();

        // MySQL unique index birden fazla NULL'a izin verir; paylaşılmamış satırlar çakışmaz.
        builder
            .HasIndex(p => p.ShareToken)
            .IsUnique();

        // Bildirim dalgası sorgusu: WHERE Year = ? AND IsEligible AND NotifiedAt IS NULL
        builder
            .HasIndex(p => new { p.Year, p.IsEligible, p.NotifiedAt });

        builder
            .ToTable("YearInReviews");
    }
}
