using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class PublicServiceCatalogConfiguration : IEntityTypeConfiguration<PublicServiceCatalog>
{
    public void Configure(EntityTypeBuilder<PublicServiceCatalog> builder)
    {
        builder.ToTable("public_services");

        builder.HasKey(p => p.Service);

        builder.Property(p => p.Service)
            .HasColumnName("service")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(p => p.DisplayName)
            .HasColumnName("display_name")
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(p => p.Description)
            .HasColumnName("description")
            .HasMaxLength(512)
            .IsRequired();

        builder.Property(p => p.Category)
            .HasColumnName("category")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(p => p.SortOrder)
            .HasColumnName("sort_order")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(p => p.IsActive)
            .HasColumnName("is_active")
            .HasDefaultValue(true)
            .IsRequired();

        builder.HasOne(p => p.ServiceCatalogItem)
            .WithOne(s => s.PublicCatalog)
            .HasForeignKey<PublicServiceCatalog>(p => p.Service)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasData(
            new PublicServiceCatalog
            {
                Service = "NVDA_TICKER",
                DisplayName = "NVIDIA (NVDA)",
                Description = "Daily price action, volume, and market sentiment digest for NVIDIA Corporation.",
                Category = "Equities",
                SortOrder = 1,
                IsActive = true
            },
            new PublicServiceCatalog
            {
                Service = "MSFT_TICKER",
                DisplayName = "Microsoft (MSFT)",
                Description = "Daily price action, volume, and market sentiment digest for Microsoft Corporation.",
                Category = "Equities",
                SortOrder = 2,
                IsActive = true
            },
            new PublicServiceCatalog
            {
                Service = "TEST_MOCK",
                DisplayName = "Test Mock Digest",
                Description = "Deterministic mock market source for pipeline and email preview verification.",
                Category = "Testing",
                SortOrder = 99,
                IsActive = true
            });
    }
}
