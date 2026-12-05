using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class ServiceCatalogConfiguration : IEntityTypeConfiguration<ServiceCatalogItem>
{
    public void Configure(EntityTypeBuilder<ServiceCatalogItem> builder)
    {
        builder.ToTable("services");

        builder.HasKey(s => s.Service);

        builder.Property(s => s.Service)
            .HasColumnName("service")
            .HasMaxLength(64)
            .IsRequired();

        // Deterministic catalog seed: NVDA_TICKER, MSFT_TICKER, TEST_MOCK
        builder.HasData(
            new ServiceCatalogItem { Service = "NVDA_TICKER" },
            new ServiceCatalogItem { Service = "MSFT_TICKER" },
            new ServiceCatalogItem { Service = "TEST_MOCK" });
    }
}
