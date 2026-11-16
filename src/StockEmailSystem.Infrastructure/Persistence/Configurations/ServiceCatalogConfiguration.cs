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

        builder.Property(s => s.AcceptsDatabento)
            .HasColumnName("acceptsDatabento")
            .IsRequired();

        builder.Property(s => s.AcceptsApifySentiment)
            .HasColumnName("acceptsApifySentiment")
            .IsRequired();

        builder.Property(s => s.AcceptsArbitraryDataClient)
            .HasColumnName("acceptsArbitraryDataClient")
            .IsRequired();

        // Initial test DB seed: only NVDA_TICKER, MSFT_TICKER, and TEST_MOCK
        builder.HasData(
            new ServiceCatalogItem
            {
                Service = "NVDA_TICKER",
                AcceptsDatabento = true,
                AcceptsApifySentiment = true,
                AcceptsArbitraryDataClient = true
            },
            new ServiceCatalogItem
            {
                Service = "MSFT_TICKER",
                AcceptsDatabento = true,
                AcceptsApifySentiment = true,
                AcceptsArbitraryDataClient = true
            },
            new ServiceCatalogItem
            {
                Service = "TEST_MOCK",
                AcceptsDatabento = false,
                AcceptsApifySentiment = false,
                AcceptsArbitraryDataClient = true
            });
    }
}
