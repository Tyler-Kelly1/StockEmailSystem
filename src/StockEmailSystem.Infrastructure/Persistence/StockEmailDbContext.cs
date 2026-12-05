using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Infrastructure.Identity;

namespace StockEmailSystem.Infrastructure.Persistence;

public sealed class StockEmailDbContext
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>, IDataProtectionKeyContext
{
    public StockEmailDbContext(DbContextOptions<StockEmailDbContext> options)
        : base(options)
    {
    }

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<ApplicationUser> IdentityUsers => Set<ApplicationUser>();

    public new DbSet<User> Users => Set<User>();

    public DbSet<ServiceCatalogItem> Services => Set<ServiceCatalogItem>();

    public DbSet<ServiceAllowedSource> ServiceAllowedSources => Set<ServiceAllowedSource>();

    public DbSet<PublicServiceCatalog> PublicServices => Set<PublicServiceCatalog>();

    public DbSet<DataSourceInfo> DataSources => Set<DataSourceInfo>();

    public DbSet<PublicDataSourceCatalog> PublicDataSources => Set<PublicDataSourceCatalog>();

    public DbSet<UserJob> UserJobs => Set<UserJob>();

    public DbSet<UserSelectedService> UserSelectedServices => Set<UserSelectedService>();

    public DbSet<UserSelectedSource> UserSelectedSources => Set<UserSelectedSource>();

    public DbSet<RawDataCacheEntry> RawDataCache => Set<RawDataCacheEntry>();

    public DbSet<CombinationCacheEntry> CombinationCache => Set<CombinationCacheEntry>();

    public DbSet<InFlightWebhookRun> InFlightWebhookRuns => Set<InFlightWebhookRun>();

    public DbSet<WebhookJobWaiter> WebhookJobWaiters => Set<WebhookJobWaiter>();

    public DbSet<EmailQueueItem> EmailQueue => Set<EmailQueueItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(StockEmailDbContext).Assembly);
    }
}
