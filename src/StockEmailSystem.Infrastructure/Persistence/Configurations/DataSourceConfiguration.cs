using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class DataSourceConfiguration : IEntityTypeConfiguration<DataSourceInfo>
{
    public void Configure(EntityTypeBuilder<DataSourceInfo> builder)
    {
        builder.ToTable("datasources");

        builder.HasKey(d => d.DataSource);

        builder.Property(d => d.DataSource)
            .HasColumnName("dataSource")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(d => d.CostPerRequest)
            .HasColumnName("costPerRequest")
            .HasPrecision(18, 6);

        // Leave costPerRequest null/blank for now per V2 specification
        builder.HasData(
            new DataSourceInfo { DataSource = DataSourceIds.Databento, CostPerRequest = null },
            new DataSourceInfo { DataSource = DataSourceIds.ApifySentiment, CostPerRequest = null },
            new DataSourceInfo { DataSource = DataSourceIds.ArbitraryDataClient, CostPerRequest = null });
    }
}
