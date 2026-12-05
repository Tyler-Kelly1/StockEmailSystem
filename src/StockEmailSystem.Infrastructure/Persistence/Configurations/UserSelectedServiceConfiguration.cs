using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class UserSelectedServiceConfiguration : IEntityTypeConfiguration<UserSelectedService>
{
    public void Configure(EntityTypeBuilder<UserSelectedService> builder)
    {
        builder.ToTable("user_selected_services");

        builder.HasKey(s => new { s.Uuid, s.JobId, s.Service });

        builder.Property(s => s.Uuid)
            .HasColumnName("uuid")
            .IsRequired();

        builder.Property(s => s.JobId)
            .HasColumnName("jobId")
            .IsRequired();

        builder.Property(s => s.Service)
            .HasColumnName("service")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(s => s.DisplayOrder)
            .HasColumnName("display_order")
            .HasDefaultValue(0)
            .IsRequired();

        builder.HasOne(s => s.Job)
            .WithMany(j => j.SelectedServices)
            .HasPrincipalKey(j => new { j.Uuid, j.JobId })
            .HasForeignKey(s => new { s.Uuid, s.JobId })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(s => s.ServiceCatalogItem)
            .WithMany(c => c.SelectedByUsers)
            .HasForeignKey(s => s.Service)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
