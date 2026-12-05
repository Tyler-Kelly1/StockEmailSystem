using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class EmailQueueItemConfiguration : IEntityTypeConfiguration<EmailQueueItem>
{
    public void Configure(EntityTypeBuilder<EmailQueueItem> builder)
    {
        builder.ToTable("email_queue");

        builder.HasKey(e => e.QueueId);

        builder.Property(e => e.QueueId)
            .HasColumnName("queue_id")
            .ValueGeneratedNever();

        builder.Property(e => e.JobId)
            .HasColumnName("job_id")
            .IsRequired();

        builder.Property(e => e.UserUuid)
            .HasColumnName("user_uuid")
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
            .HasMaxLength(32)
            .HasConversion(
                v => EmailQueueStatusValues.ToDatabaseValue(v),
                v => EmailQueueStatusValues.FromDatabaseValue(v))
            .IsRequired();

        builder.Property(e => e.RecipientEmail)
            .HasColumnName("recipient_email")
            .HasMaxLength(320)
            .IsRequired();

        builder.Property(e => e.Subject)
            .HasColumnName("subject")
            .HasMaxLength(512)
            .IsRequired();

        builder.Property(e => e.RawMime)
            .HasColumnName("raw_mime");

        builder.Property(e => e.ServiceCount)
            .HasColumnName("service_count")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(e => e.IsDegraded)
            .HasColumnName("is_degraded")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(e => e.ReleaseAtUtc)
            .HasColumnName("release_at_utc")
            .IsRequired();

        builder.Property(e => e.ReleaseGraceUntilUtc)
            .HasColumnName("release_grace_until_utc");

        builder.Property(e => e.SentAtUtc)
            .HasColumnName("sent_at_utc");

        builder.Property(e => e.SesMessageId)
            .HasColumnName("ses_message_id")
            .HasMaxLength(256);

        builder.Property(e => e.RetryCount)
            .HasColumnName("retry_count")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(e => e.LastError)
            .HasColumnName("last_error");

        builder.Property(e => e.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasDefaultValueSql("now()")
            .IsRequired();

        builder.Property(e => e.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasDefaultValueSql("now()")
            .IsRequired();

        builder.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserUuid)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasAlternateKey(e => new { e.JobId, e.EtDate, e.TimeSlot })
            .HasName("UQ_email_queue_job_slot");

        builder.HasIndex(e => new { e.Status, e.ReleaseAtUtc })
            .HasDatabaseName("IX_email_queue_release_window");

        builder.HasIndex(e => new { e.UserUuid, e.SentAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName("IX_email_queue_user_sent");

        builder.HasIndex(e => e.SentAtUtc)
            .HasDatabaseName("IX_email_queue_sent_cleanup")
            .HasFilter("status = 'SENT' AND raw_mime IS NOT NULL");
    }
}
