using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public static class V2SeedIds
{
    public static readonly Guid TylerUserUuid = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid TylerMorningJobId = Guid.Parse("22222222-2222-2222-2222-222222222222");
}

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

        builder.HasData(new User
        {
            Uuid = V2SeedIds.TylerUserUuid,
            UserName = "Tyler",
            Email = "tyler.s.kelly1010@gmail.com"
        });
    }
}
