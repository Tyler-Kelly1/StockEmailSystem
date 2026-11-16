using Microsoft.EntityFrameworkCore;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence;

public sealed class StockEmailDbContext : DbContext
{
    public StockEmailDbContext(DbContextOptions<StockEmailDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();

    public DbSet<ServiceCatalogItem> Services => Set<ServiceCatalogItem>();

    public DbSet<DataSourceInfo> DataSources => Set<DataSourceInfo>();

    public DbSet<UserJob> UserJobs => Set<UserJob>();

    public DbSet<UserSelectedService> UserSelectedServices => Set<UserSelectedService>();

    public DbSet<UserSelectedSource> UserSelectedSources => Set<UserSelectedSource>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(StockEmailDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
