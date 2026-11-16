using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Configurations;

public sealed class UserSelectedSourceConfiguration : IEntityTypeConfiguration<UserSelectedSource>
{
    public void Configure(EntityTypeBuilder<UserSelectedSource> builder)
    {
        builder.ToTable("user_selected_sources");

        builder.HasKey(s => new { s.Uuid, s.JobId, s.Service, s.DataSource });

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

        builder.Property(s => s.DataSource)
            .HasColumnName("dataSource")
            .HasMaxLength(64)
            .IsRequired();

        builder.HasOne(s => s.SelectedService)
            .WithMany(svc => svc.SelectedSources)
            .HasForeignKey(s => new { s.Uuid, s.JobId, s.Service })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(s => s.DataSourceInfo)
            .WithMany(d => d.SelectedByUsers)
            .HasForeignKey(s => s.DataSource)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasData(
            new UserSelectedSource
            {
                Uuid = V2SeedIds.TylerUserUuid,
                JobId = V2SeedIds.TylerMorningJobId,
                Service = "NVDA_TICKER",
                DataSource = DataSourceIds.Databento
            },
            new UserSelectedSource
            {
                Uuid = V2SeedIds.TylerUserUuid,
                JobId = V2SeedIds.TylerMorningJobId,
                Service = "NVDA_TICKER",
                DataSource = DataSourceIds.ApifySentiment
            },
            new UserSelectedSource
            {
                Uuid = V2SeedIds.TylerUserUuid,
                JobId = V2SeedIds.TylerMorningJobId,
                Service = "MSFT_TICKER",
                DataSource = DataSourceIds.Databento
            },
            new UserSelectedSource
            {
                Uuid = V2SeedIds.TylerUserUuid,
                JobId = V2SeedIds.TylerMorningJobId,
                Service = "TEST_MOCK",
                DataSource = DataSourceIds.ArbitraryDataClient
            });
    }
}
