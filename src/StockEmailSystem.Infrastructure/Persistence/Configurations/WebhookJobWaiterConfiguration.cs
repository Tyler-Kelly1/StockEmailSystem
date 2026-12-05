using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class WebhookJobWaiterConfiguration : IEntityTypeConfiguration<WebhookJobWaiter>
{
    public void Configure(EntityTypeBuilder<WebhookJobWaiter> builder)
    {
        builder.ToTable("webhook_job_waiters");

        builder.HasKey(w => w.WaiterId);

        builder.Property(w => w.WaiterId)
            .HasColumnName("waiter_id")
            .ValueGeneratedNever();

        builder.Property(w => w.RunId)
            .HasColumnName("run_id")
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(w => w.JobId)
            .HasColumnName("job_id")
            .IsRequired();

        builder.Property(w => w.EtDate)
            .HasColumnName("et_date")
            .HasColumnType("date")
            .IsRequired();

        builder.Property(w => w.TimeSlot)
            .HasColumnName("time_slot")
            .HasMaxLength(5)
            .IsRequired();

        builder.Property(w => w.CorrelationId)
            .HasColumnName("correlation_id")
            .IsRequired();

        builder.Property(w => w.ReleaseImmediately)
            .HasColumnName("release_immediately")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(w => w.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasDefaultValueSql("now()")
            .IsRequired();

        builder.HasOne(w => w.WebhookRun)
            .WithMany(r => r.Waiters)
            .HasForeignKey(w => w.RunId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(w => new { w.RunId, w.JobId, w.EtDate, w.TimeSlot, w.CorrelationId })
            .IsUnique()
            .HasDatabaseName("UQ_webhook_job_waiters_run_job");

        builder.HasIndex(w => new { w.JobId, w.EtDate, w.TimeSlot, w.CorrelationId })
            .HasDatabaseName("IX_webhook_job_waiters_job_lookup");
    }
}
