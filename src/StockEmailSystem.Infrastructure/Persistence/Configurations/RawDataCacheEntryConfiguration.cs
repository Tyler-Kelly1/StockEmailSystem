using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class RawDataCacheEntryConfiguration : IEntityTypeConfiguration<RawDataCacheEntry>
{
    public void Configure(EntityTypeBuilder<RawDataCacheEntry> builder)
    {
        builder.ToTable("raw_data_cache");

        builder.HasKey(e => new { e.DataSource, e.Service, e.EtDate, e.TimeSlot });

        builder.Property(e => e.DataSource)
            .HasColumnName("data_source")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(e => e.Service)
            .HasColumnName("service")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(e => e.EtDate)
            .HasColumnName("et_date")
            .HasColumnType("date")
            .IsRequired();

        builder.Property(e => e.TimeSlot)
            .HasColumnName("time_slot")
            .HasMaxLength(5)
            .IsRequired();

        builder.Property(e => e.Status)
            .HasColumnName("status")
            .HasMaxLength(16)
            .HasConversion(
                v => CacheGateStatusValues.ToDatabaseValue(v),
                v => CacheGateStatusValues.FromDatabaseValue(v))
            .IsRequired();

        builder.Property(e => e.PayloadJson)
            .HasColumnName("payload_json")
            .HasColumnType("jsonb");

        builder.Property(e => e.OwnerWorkerId)
            .HasColumnName("owner_worker_id")
            .HasMaxLength(128);

        builder.Property(e => e.AttemptCount)
            .HasColumnName("attempt_count")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(e => e.LockedUntilUtc)
            .HasColumnName("locked_until_utc");

        builder.Property(e => e.RetryAfterUtc)
            .HasColumnName("retry_after_utc");

        builder.Property(e => e.ExpiresAtUtc)
            .HasColumnName("expires_at_utc")
            .IsRequired();

        builder.Property(e => e.ErrorMessage)
            .HasColumnName("error_message");

        builder.Property(e => e.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasDefaultValueSql("now()")
            .IsRequired();

        builder.HasIndex(e => e.ExpiresAtUtc)
            .HasDatabaseName("IX_raw_data_cache_expires_at");

        builder.HasIndex(e => e.LockedUntilUtc)
            .HasDatabaseName("IX_raw_data_cache_pending_lease")
            .HasFilter("status = 'PENDING'");
    }
}
