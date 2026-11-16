using Microsoft.EntityFrameworkCore;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Repositories;

public sealed class UserJobRepository : IUserJobRepository
{
    private readonly StockEmailDbContext _dbContext;

    public UserJobRepository(StockEmailDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<UserJob>> GetByUserUuidAsync(Guid userUuid, CancellationToken cancellationToken = default) =>
        await _dbContext.UserJobs
            .AsNoTracking()
            .Include(j => j.SelectedServices)
                .ThenInclude(s => s.SelectedSources)
            .Where(j => j.Uuid == userUuid)
            .OrderBy(j => j.TriggerTimeStamp)
            .ToListAsync(cancellationToken);

    public async Task<UserJob?> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken = default) =>
        await _dbContext.UserJobs
            .Include(j => j.SelectedServices)
                .ThenInclude(s => s.SelectedSources)
            .FirstOrDefaultAsync(j => j.JobId == jobId, cancellationToken);

    public async Task<IReadOnlyList<UserJob>> GetJobsWithSelectionsForSlotAsync(
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default) =>
        await _dbContext.UserJobs
            .AsNoTracking()
            .Include(j => j.User)
            .Include(j => j.SelectedServices)
                .ThenInclude(s => s.SelectedSources)
            .Where(j => j.TriggerTimeStamp == timeSlot.Value)
            .OrderBy(j => j.User.UserName)
            .ThenBy(j => j.JobId)
            .ToListAsync(cancellationToken);

    public async Task<UserJob> AddAsync(UserJob job, CancellationToken cancellationToken = default)
    {
        _dbContext.UserJobs.Add(job);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return job;
    }

    public async Task<UserJob> UpdateAsync(UserJob job, CancellationToken cancellationToken = default)
    {
        _dbContext.UserJobs.Update(job);
        await _dbContext.SaveChangesAsync(cancellationToken);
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

    public async Task<UserSelectedService?> GetSelectedServiceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        CancellationToken cancellationToken = default) =>
        await _dbContext.UserSelectedServices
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
            .FirstOrDefaultAsync(s => s.Service == service, cancellationToken);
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
