using StockEmailSystem.DBAccessor.Contracts;
using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.DBAccessor.Services;

/// <summary>
/// CRUD and validation service for users, users_jobs, user_selected_services, user_selected_sources,
/// and read-only datasources. Does NOT expose the internal services catalog.
/// </summary>
public interface IDbAccessorService
{
    Task<IReadOnlyList<UserDto>> GetAllUsersAsync(CancellationToken cancellationToken = default);

    Task<UserDto?> GetUserByUuidAsync(Guid uuid, CancellationToken cancellationToken = default);

    Task<Result<UserDto>> CreateUserAsync(CreateUserRequest request, CancellationToken cancellationToken = default);

    Task<Result<UserDto?>> UpdateUserAsync(Guid uuid, UpdateUserRequest request, CancellationToken cancellationToken = default);

    Task<bool> DeleteUserAsync(Guid uuid, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserJobDto>?> GetUserJobsAsync(Guid userUuid, CancellationToken cancellationToken = default);

    Task<Result<UserJobDto?>> CreateUserJobAsync(
        Guid userUuid,
        CreateUserJobRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<UserJobDto?>> UpdateUserJobAsync(
        Guid userUuid,
        Guid jobId,
        UpdateUserJobRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteUserJobAsync(Guid userUuid, Guid jobId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserSelectedServiceDto>?> GetSelectedServicesAsync(
        Guid userUuid,
        Guid jobId,
        CancellationToken cancellationToken = default);

    Task<Result<UserSelectedServiceDto?>> AddSelectedServiceAsync(
        Guid userUuid,
        Guid jobId,
        AddSelectedServiceRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteSelectedServiceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserSelectedSourceDto>?> GetSelectedSourcesAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        CancellationToken cancellationToken = default);

    Task<Result<UserSelectedSourceDto?>> AddSelectedSourceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        AddSelectedSourceRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteSelectedSourceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        string dataSource,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DataSourceSummaryDto>> GetAvailableDataSourcesAsync(
        CancellationToken cancellationToken = default);
}
