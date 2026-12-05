using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class ServiceAllowedSourceConfiguration : IEntityTypeConfiguration<ServiceAllowedSource>
{
    public void Configure(EntityTypeBuilder<ServiceAllowedSource> builder)
    {
        builder.ToTable("service_allowed_sources");

        builder.HasKey(x => new { x.Service, x.DataSource });

        builder.Property(x => x.Service)
            .HasColumnName("service")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.DataSource)
            .HasColumnName("data_source")
            .HasMaxLength(64)
            .IsRequired();

        builder.HasOne(x => x.ServiceCatalogItem)
            .WithMany(s => s.AllowedSources)
            .HasForeignKey(x => x.Service)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.DataSourceInfo)
            .WithMany(d => d.AllowedForServices)
            .HasForeignKey(x => x.DataSource)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasData(
            new ServiceAllowedSource { Service = "NVDA_TICKER", DataSource = DataSourceIds.Databento },
            new ServiceAllowedSource { Service = "NVDA_TICKER", DataSource = DataSourceIds.ApifySentiment },
            new ServiceAllowedSource { Service = "NVDA_TICKER", DataSource = DataSourceIds.ArbitraryDataClient },
            new ServiceAllowedSource { Service = "MSFT_TICKER", DataSource = DataSourceIds.Databento },
            new ServiceAllowedSource { Service = "MSFT_TICKER", DataSource = DataSourceIds.ApifySentiment },
            new ServiceAllowedSource { Service = "MSFT_TICKER", DataSource = DataSourceIds.ArbitraryDataClient },
            new ServiceAllowedSource { Service = "TEST_MOCK", DataSource = DataSourceIds.ArbitraryDataClient });
    }
}
