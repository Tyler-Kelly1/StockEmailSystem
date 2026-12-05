using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class InFlightWebhookRunConfiguration : IEntityTypeConfiguration<InFlightWebhookRun>
{
    public void Configure(EntityTypeBuilder<InFlightWebhookRun> builder)
    {
        builder.ToTable("in_flight_webhook_runs");

        builder.HasKey(r => r.RunId);

        builder.Property(r => r.RunId)
            .HasColumnName("run_id")
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(r => r.DataSourceId)
            .HasColumnName("data_source_id")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(r => r.EtDate)
            .HasColumnName("et_date")
            .HasColumnType("date")
            .IsRequired();

        builder.Property(r => r.TimeSlot)
            .HasColumnName("time_slot")
            .HasMaxLength(5)
            .IsRequired();

        builder.Property(r => r.DefaultDatasetId)
            .HasColumnName("default_dataset_id")
            .HasMaxLength(128);

        builder.Property(r => r.ServicesJson)
            .HasColumnName("services_json")
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(r => r.Status)
            .HasColumnName("status")
            .HasMaxLength(32)
            .HasConversion(
                v => WebhookRunStatusValues.ToDatabaseValue(v),
                v => WebhookRunStatusValues.FromDatabaseValue(v))
            .IsRequired();

        builder.Property(r => r.TimeoutAtUtc)
            .HasColumnName("timeout_at_utc")
            .IsRequired();

        builder.Property(r => r.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasDefaultValueSql("now()")
            .IsRequired();

        builder.Property(r => r.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasDefaultValueSql("now()")
            .IsRequired();

        builder.Property(r => r.ErrorMessage)
            .HasColumnName("error_message");

        builder.HasIndex(r => new { r.DataSourceId, r.EtDate, r.TimeSlot, r.Status })
            .HasDatabaseName("IX_in_flight_webhook_runs_slot_lookup");

        builder.HasIndex(r => r.TimeoutAtUtc)
            .HasDatabaseName("IX_in_flight_webhook_runs_timeout")
            .HasFilter("status = 'AWAITING_WEBHOOK'");
    }
}
