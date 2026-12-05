using Microsoft.EntityFrameworkCore;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Repositories;

public sealed class UserJobRepository : IUserJobRepository
{
    private readonly StockEmailDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public UserJobRepository(StockEmailDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<UserJob>> GetByUserUuidAsync(Guid userUuid, CancellationToken cancellationToken = default) =>
        await _dbContext.UserJobs
            .AsNoTracking()
            .Include(j => j.SelectedServices.OrderBy(s => s.DisplayOrder).ThenBy(s => s.Service))
                .ThenInclude(s => s.SelectedSources)
            .Where(j => j.Uuid == userUuid)
            .OrderBy(j => j.TriggerTimeStamp)
            .ThenBy(j => j.JobId)
            .ToListAsync(cancellationToken);

    public async Task<UserJob?> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken = default) =>
        await _dbContext.UserJobs
            .AsNoTracking()
            .Include(j => j.User)
            .Include(j => j.SelectedServices.OrderBy(s => s.DisplayOrder).ThenBy(s => s.Service))
                .ThenInclude(s => s.SelectedSources)
            .FirstOrDefaultAsync(j => j.JobId == jobId, cancellationToken);

    public async Task<UserJob?> GetByUserAndJobIdAsync(
        Guid userUuid,
        Guid jobId,
        CancellationToken cancellationToken = default) =>
        await _dbContext.UserJobs
            .AsNoTracking()
            .Include(j => j.User)
            .Include(j => j.SelectedServices.OrderBy(s => s.DisplayOrder).ThenBy(s => s.Service))
                .ThenInclude(s => s.SelectedSources)
            .FirstOrDefaultAsync(j => j.Uuid == userUuid && j.JobId == jobId, cancellationToken);

    public async Task<IReadOnlyList<UserJob>> GetJobsWithSelectionsForSlotAsync(
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default) =>
        await _dbContext.UserJobs
            .AsNoTracking()
            .Include(j => j.User)
            .Include(j => j.SelectedServices.OrderBy(s => s.DisplayOrder).ThenBy(s => s.Service))
                .ThenInclude(s => s.SelectedSources)
            .Where(j => j.TriggerTimeStamp == timeSlot.Value)
            .OrderBy(j => j.User.UserName)
            .ThenBy(j => j.JobId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<UserJob>> GetEnabledJobsForSlotAsync(
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default) =>
        await _dbContext.UserJobs
            .AsNoTracking()
            .Include(j => j.User)
            .Include(j => j.SelectedServices.OrderBy(s => s.DisplayOrder).ThenBy(s => s.Service))
                .ThenInclude(s => s.SelectedSources)
            .Where(j => j.IsEnabled && j.TriggerTimeStamp == timeSlot.Value)
            .OrderBy(j => j.User.UserName)
            .ThenBy(j => j.JobId)
            .ToListAsync(cancellationToken);

    public async Task<UserJob> AddAsync(UserJob job, CancellationToken cancellationToken = default)
    {
        job.UpdatedAtUtc = _timeProvider.GetUtcNow();
        _dbContext.UserJobs.Add(job);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return job;
    }

    public async Task<UserJob> UpdateAsync(UserJob job, CancellationToken cancellationToken = default)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var tracked = await _dbContext.UserJobs
            .FirstOrDefaultAsync(j => j.JobId == job.JobId, cancellationToken)
            ?? throw new InvalidOperationException($"UserJob '{job.JobId}' was not found.");

        tracked.TriggerTimeStamp = job.TriggerTimeStamp;
        tracked.DisplayName = job.DisplayName;
        tracked.IsEnabled = job.IsEnabled;
        tracked.UpdatedAtUtc = nowUtc;

        await _dbContext.SaveChangesAsync(cancellationToken);

        job.UpdatedAtUtc = nowUtc;
        return job;
    }

    public async Task<bool> DeleteAsync(Guid userUuid, Guid jobId, CancellationToken cancellationToken = default)
    {
        var job = await _dbContext.UserJobs
            .FirstOrDefaultAsync(j => j.Uuid == userUuid && j.JobId == jobId, cancellationToken);
        if (job is null)
        {
            return false;
        }

        _dbContext.UserJobs.Remove(job);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<UserJob?> ReplaceJobSelectionsAtomicAsync(
        Guid userUuid,
        Guid jobId,
        string triggerTimeStamp,
        string? displayName,
        bool isEnabled,
        IReadOnlyList<JobServiceSelectionInput> selections,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var job = await _dbContext.UserJobs
            .Include(j => j.SelectedServices)
                .ThenInclude(s => s.SelectedSources)
            .FirstOrDefaultAsync(j => j.Uuid == userUuid && j.JobId == jobId, cancellationToken);

        if (job is null)
        {
            return null;
        }

        job.TriggerTimeStamp = triggerTimeStamp;
        job.DisplayName = displayName;
        job.IsEnabled = isEnabled;
        job.UpdatedAtUtc = _timeProvider.GetUtcNow();

        if (job.SelectedServices.Count > 0)
        {
            _dbContext.UserSelectedServices.RemoveRange(job.SelectedServices);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        foreach (var selection in selections.OrderBy(s => s.DisplayOrder))
        {
            var selectedService = new UserSelectedService
            {
                Uuid = userUuid,
                JobId = jobId,
                Service = selection.Service,
                DisplayOrder = selection.DisplayOrder
            };

            foreach (var source in selection.DataSources.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                selectedService.SelectedSources.Add(new UserSelectedSource
                {
                    Uuid = userUuid,
                    JobId = jobId,
                    Service = selection.Service,
                    DataSource = source
                });
            }

            _dbContext.UserSelectedServices.Add(selectedService);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetByUserAndJobIdAsync(userUuid, jobId, cancellationToken);
    }

    public async Task<bool> UpdateServiceDisplayOrderAsync(
        Guid userUuid,
        Guid jobId,
        IReadOnlyList<string> orderedServices,
        CancellationToken cancellationToken = default)
    {
        var job = await _dbContext.UserJobs
            .Include(j => j.SelectedServices)
            .FirstOrDefaultAsync(j => j.Uuid == userUuid && j.JobId == jobId, cancellationToken);

        if (job is null)
        {
            return false;
        }

        var orderLookup = orderedServices
            .Select((svc, index) => (Service: svc, Index: index))
            .ToDictionary(x => x.Service, x => x.Index, StringComparer.OrdinalIgnoreCase);

        var fallbackOrder = orderedServices.Count;
        foreach (var selectedService in job.SelectedServices)
        {
            selectedService.DisplayOrder = orderLookup.TryGetValue(selectedService.Service, out var order)
                ? order
                : fallbackOrder++;
        }

        job.UpdatedAtUtc = _timeProvider.GetUtcNow();
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<UserSelectedService?> GetSelectedServiceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        CancellationToken cancellationToken = default) =>
        await _dbContext.UserSelectedServices
            .AsNoTracking()
            .Include(s => s.SelectedSources)
            .FirstOrDefaultAsync(
                s => s.Uuid == userUuid && s.JobId == jobId && s.Service == service,
                cancellationToken);

    public async Task<UserSelectedService> AddSelectedServiceAsync(
        UserSelectedService selectedService,
        CancellationToken cancellationToken = default)
    {
        _dbContext.UserSelectedServices.Add(selectedService);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return selectedService;
    }

    public async Task<bool> DeleteSelectedServiceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.UserSelectedServices
            .FirstOrDefaultAsync(
                s => s.Uuid == userUuid && s.JobId == jobId && s.Service == service,
                cancellationToken);
        if (entity is null)
        {
            return false;
        }

        _dbContext.UserSelectedServices.Remove(entity);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<UserSelectedSource?> GetSelectedSourceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        string dataSource,
        CancellationToken cancellationToken = default) =>
        await _dbContext.UserSelectedSources
            .AsNoTracking()
            .FirstOrDefaultAsync(
                s => s.Uuid == userUuid &&
                     s.JobId == jobId &&
                     s.Service == service &&
                     s.DataSource == dataSource,
                cancellationToken);

    public async Task<UserSelectedSource> AddSelectedSourceAsync(
        UserSelectedSource selectedSource,
        CancellationToken cancellationToken = default)
    {
        _dbContext.UserSelectedSources.Add(selectedSource);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return selectedSource;
    }

    public async Task<bool> DeleteSelectedSourceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        string dataSource,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.UserSelectedSources
            .FirstOrDefaultAsync(
                s => s.Uuid == userUuid &&
                     s.JobId == jobId &&
                     s.Service == service &&
                     s.DataSource == dataSource,
                cancellationToken);
        if (entity is null)
        {
            return false;
        }

        _dbContext.UserSelectedSources.Remove(entity);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }
}

public sealed class ServiceCatalogRepository : IServiceCatalogRepository
{
    private readonly StockEmailDbContext _dbContext;

    public ServiceCatalogRepository(StockEmailDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<ServiceCatalogItem?> GetByNameAsync(string service, CancellationToken cancellationToken = default) =>
        await _dbContext.Services
            .AsNoTracking()
            .Include(s => s.AllowedSources)
            .Include(s => s.PublicCatalog)
            .FirstOrDefaultAsync(s => s.Service == service, cancellationToken);

    public async Task<IReadOnlyList<ServiceCatalogItem>> GetAllWithAllowedSourcesAsync(
        CancellationToken cancellationToken = default) =>
        await _dbContext.Services
            .AsNoTracking()
            .Include(s => s.AllowedSources)
            .Include(s => s.PublicCatalog)
            .OrderBy(s => s.Service)
            .ToListAsync(cancellationToken);
}

public sealed class DataSourceRepository : IDataSourceRepository
{
    private readonly StockEmailDbContext _dbContext;

    public DataSourceRepository(StockEmailDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<DataSourceInfo>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await _dbContext.DataSources
            .AsNoTracking()
            .OrderBy(d => d.DataSource)
            .ToListAsync(cancellationToken);

    public async Task<DataSourceInfo?> GetByNameAsync(string dataSource, CancellationToken cancellationToken = default) =>
        await _dbContext.DataSources
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.DataSource == dataSource, cancellationToken);
}
