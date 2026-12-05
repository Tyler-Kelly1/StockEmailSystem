using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Infrastructure.Identity;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");

        builder.HasKey(u => u.Uuid);

        builder.Property(u => u.Uuid)
            .HasColumnName("uuid")
            .ValueGeneratedNever();

        builder.Property(u => u.UserName)
            .HasColumnName("username")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(u => u.Email)
            .HasColumnName("email")
            .HasMaxLength(320)
            .IsRequired();

        builder.Property(u => u.SubscriptionPlan)
            .HasColumnName("subscription_plan")
            .HasMaxLength(32)
            .HasDefaultValue("Free")
            .IsRequired();

        builder.Property(u => u.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasDefaultValueSql("now()")
            .IsRequired();

        builder.HasOne<ApplicationUser>()
            .WithOne()
            .HasForeignKey<User>(u => u.Uuid)
            .HasPrincipalKey<ApplicationUser>(a => a.Id)
            .HasConstraintName("FK_users_AspNetUsers_uuid")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
