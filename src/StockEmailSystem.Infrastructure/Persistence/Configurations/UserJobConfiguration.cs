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

        builder.HasIndex(j => new { j.Uuid, j.JobId })
            .IsUnique();

        builder.HasIndex(j => j.TriggerTimeStamp);

        builder.HasOne(j => j.User)
            .WithMany(u => u.Jobs)
            .HasForeignKey(j => j.Uuid)
            .OnDelete(DeleteBehavior.Cascade);

        // Seed Tyler's 08:00 ET test job
        builder.HasData(new UserJob
        {
            JobId = V2SeedIds.TylerMorningJobId,
            Uuid = V2SeedIds.TylerUserUuid,
            TriggerTimeStamp = "08:00"
        });
    }
}
