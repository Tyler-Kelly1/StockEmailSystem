using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Infrastructure.Identity;

namespace StockEmailSystem.Infrastructure.Persistence;

public static class DevelopmentSeedIds
{
    public static readonly Guid TylerUserUuid = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid TylerMorningJobId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public const string DefaultDevPassword = "DevPassword123!";
}

/// <summary>
/// Idempotent test/development seeder creating the local subscriber account ("Tyler")
/// through ASP.NET Core Identity plus the default 08:00 ET test job and selections.
/// </summary>
public sealed class DevelopmentDataSeeder
{
    private readonly StockEmailDbContext _dbContext;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly TimeProvider _timeProvider;

    public DevelopmentDataSeeder(
        StockEmailDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _timeProvider = timeProvider;
    }

    public async Task SeedAsync(
        string? devPassword = null,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var password = string.IsNullOrWhiteSpace(devPassword)
            ? DevelopmentSeedIds.DefaultDevPassword
            : devPassword;

        var identityUser = await _userManager.FindByIdAsync(DevelopmentSeedIds.TylerUserUuid.ToString());
        if (identityUser is null)
        {
            identityUser = new ApplicationUser
            {
                Id = DevelopmentSeedIds.TylerUserUuid,
                UserName = "Tyler",
                Email = "tyler.s.kelly1010@gmail.com",
                EmailConfirmed = true
            };

            var createResult = await _userManager.CreateAsync(identityUser, password);
            if (!createResult.Succeeded)
            {
                var errors = string.Join("; ", createResult.Errors.Select(e => e.Description));
                throw new InvalidOperationException($"Failed to seed development Identity user 'Tyler': {errors}");
            }
        }

        var domainUser = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.Uuid == DevelopmentSeedIds.TylerUserUuid, cancellationToken);

        if (domainUser is null)
        {
            domainUser = new User
            {
                Uuid = DevelopmentSeedIds.TylerUserUuid,
                UserName = "Tyler",
                Email = "tyler.s.kelly1010@gmail.com",
                SubscriptionPlan = "Free",
                CreatedAtUtc = nowUtc
            };

            _dbContext.Users.Add(domainUser);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var jobExists = await _dbContext.UserJobs
            .AnyAsync(j => j.JobId == DevelopmentSeedIds.TylerMorningJobId, cancellationToken);

        if (!jobExists)
        {
            var job = new UserJob
            {
                JobId = DevelopmentSeedIds.TylerMorningJobId,
                Uuid = DevelopmentSeedIds.TylerUserUuid,
                TriggerTimeStamp = "08:00",
                DisplayName = "Morning Market Digest",
                IsEnabled = true,
                UpdatedAtUtc = nowUtc
            };

            _dbContext.UserJobs.Add(job);

            _dbContext.UserSelectedServices.AddRange(
                new UserSelectedService
                {
                    Uuid = DevelopmentSeedIds.TylerUserUuid,
                    JobId = DevelopmentSeedIds.TylerMorningJobId,
                    Service = "NVDA_TICKER",
                    DisplayOrder = 0
                },
                new UserSelectedService
                {
                    Uuid = DevelopmentSeedIds.TylerUserUuid,
                    JobId = DevelopmentSeedIds.TylerMorningJobId,
                    Service = "MSFT_TICKER",
                    DisplayOrder = 1
                },
                new UserSelectedService
                {
                    Uuid = DevelopmentSeedIds.TylerUserUuid,
                    JobId = DevelopmentSeedIds.TylerMorningJobId,
                    Service = "TEST_MOCK",
                    DisplayOrder = 2
                });

            _dbContext.UserSelectedSources.AddRange(
                new UserSelectedSource
                {
                    Uuid = DevelopmentSeedIds.TylerUserUuid,
                    JobId = DevelopmentSeedIds.TylerMorningJobId,
                    Service = "NVDA_TICKER",
                    DataSource = DataSourceIds.Databento
                },
                new UserSelectedSource
                {
                    Uuid = DevelopmentSeedIds.TylerUserUuid,
                    JobId = DevelopmentSeedIds.TylerMorningJobId,
                    Service = "NVDA_TICKER",
                    DataSource = DataSourceIds.ApifySentiment
                },
                new UserSelectedSource
                {
                    Uuid = DevelopmentSeedIds.TylerUserUuid,
                    JobId = DevelopmentSeedIds.TylerMorningJobId,
                    Service = "MSFT_TICKER",
                    DataSource = DataSourceIds.Databento
                },
                new UserSelectedSource
                {
                    Uuid = DevelopmentSeedIds.TylerUserUuid,
                    JobId = DevelopmentSeedIds.TylerMorningJobId,
                    Service = "TEST_MOCK",
                    DataSource = DataSourceIds.ArbitraryDataClient
                });

            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}
