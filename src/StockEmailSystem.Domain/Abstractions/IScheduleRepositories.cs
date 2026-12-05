using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Domain.Abstractions;

public sealed record JobServiceSelectionInput(
    string Service,
    int DisplayOrder,
    IReadOnlyList<string> DataSources);

public interface IUserJobRepository
{
    Task<IReadOnlyList<UserJob>> GetByUserUuidAsync(Guid userUuid, CancellationToken cancellationToken = default);

    Task<UserJob?> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<UserJob?> GetByUserAndJobIdAsync(Guid userUuid, Guid jobId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserJob>> GetJobsWithSelectionsForSlotAsync(
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserJob>> GetEnabledJobsForSlotAsync(
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default);

    Task<UserJob> AddAsync(UserJob job, CancellationToken cancellationToken = default);

    Task<UserJob> UpdateAsync(UserJob job, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid userUuid, Guid jobId, CancellationToken cancellationToken = default);

    Task<UserJob?> ReplaceJobSelectionsAtomicAsync(
        Guid userUuid,
        Guid jobId,
        string triggerTimeStamp,
        string? displayName,
        bool isEnabled,
        IReadOnlyList<JobServiceSelectionInput> selections,
        CancellationToken cancellationToken = default);

    Task<bool> UpdateServiceDisplayOrderAsync(
        Guid userUuid,
        Guid jobId,
        IReadOnlyList<string> orderedServices,
        CancellationToken cancellationToken = default);

    Task<UserSelectedService?> GetSelectedServiceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        CancellationToken cancellationToken = default);

    Task<UserSelectedService> AddSelectedServiceAsync(
        UserSelectedService selectedService,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteSelectedServiceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        CancellationToken cancellationToken = default);

    Task<UserSelectedSource?> GetSelectedSourceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        string dataSource,
        CancellationToken cancellationToken = default);

    Task<UserSelectedSource> AddSelectedSourceAsync(
        UserSelectedSource selectedSource,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteSelectedSourceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        string dataSource,
        CancellationToken cancellationToken = default);
}

public interface IServiceCatalogRepository
{
    Task<ServiceCatalogItem?> GetByNameAsync(string service, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ServiceCatalogItem>> GetAllWithAllowedSourcesAsync(CancellationToken cancellationToken = default);
}

public interface IDataSourceRepository
{
    Task<IReadOnlyList<DataSourceInfo>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<DataSourceInfo?> GetByNameAsync(string dataSource, CancellationToken cancellationToken = default);
}
