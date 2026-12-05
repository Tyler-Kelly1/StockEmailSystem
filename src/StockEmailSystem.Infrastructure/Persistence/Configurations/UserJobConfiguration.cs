using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class UserJobConfiguration : IEntityTypeConfiguration<UserJob>
{
    public void Configure(EntityTypeBuilder<UserJob> builder)
    {
        builder.ToTable("users_jobs");

        builder.HasKey(j => j.JobId);

        builder.Property(j => j.JobId)
            .HasColumnName("jobId")
            .ValueGeneratedNever();

        builder.Property(j => j.Uuid)
            .HasColumnName("uuid")
            .IsRequired();

        builder.Property(j => j.TriggerTimeStamp)
            .HasColumnName("triggerTimeStamp")
            .HasMaxLength(5)
            .IsRequired();

        builder.Property(j => j.DisplayName)
            .HasColumnName("display_name")
            .HasMaxLength(128);

        builder.Property(j => j.IsEnabled)
            .HasColumnName("is_enabled")
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(j => j.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasDefaultValueSql("now()")
            .IsRequired();

        builder.HasIndex(j => new { j.Uuid, j.JobId })
            .IsUnique();

        builder.HasIndex(j => j.TriggerTimeStamp);

        builder.HasIndex(j => new { j.IsEnabled, j.TriggerTimeStamp })
            .HasDatabaseName("IX_users_jobs_enabled_slot");

        builder.HasOne(j => j.User)
            .WithMany(u => u.Jobs)
            .HasForeignKey(j => j.Uuid)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
