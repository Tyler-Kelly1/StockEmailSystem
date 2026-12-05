using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class PublicDataSourceCatalogConfiguration : IEntityTypeConfiguration<PublicDataSourceCatalog>
{
    public void Configure(EntityTypeBuilder<PublicDataSourceCatalog> builder)
    {
        builder.ToTable("public_datasources");

        builder.HasKey(p => p.DataSource);

        builder.Property(p => p.DataSource)
            .HasColumnName("data_source")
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

        builder.Property(p => p.BadgeLabel)
            .HasColumnName("badge_label")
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

        builder.HasOne(p => p.DataSourceInfo)
            .WithOne(d => d.PublicCatalog)
            .HasForeignKey<PublicDataSourceCatalog>(p => p.DataSource)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasData(
            new PublicDataSourceCatalog
            {
                DataSource = DataSourceIds.Databento,
                DisplayName = "Databento Market Prices",
                Description = "Official US equities daily OHLCV market pricing and volume bars.",
                BadgeLabel = "Market Data",
                SortOrder = 1,
                IsActive = true
            },
            new PublicDataSourceCatalog
            {
                DataSource = DataSourceIds.ApifySentiment,
                DisplayName = "Apify Stock Sentiment",
                Description = "Aggregated news and social sentiment intelligence for supported tickers.",
                BadgeLabel = "Sentiment",
                SortOrder = 2,
                IsActive = true
            },
            new PublicDataSourceCatalog
            {
                DataSource = DataSourceIds.ArbitraryDataClient,
                DisplayName = "Test Mock Source",
                Description = "Deterministic mock payload for end-to-end verification and preview testing.",
                BadgeLabel = "Mock",
                SortOrder = 99,
                IsActive = true
            });
    }
}
