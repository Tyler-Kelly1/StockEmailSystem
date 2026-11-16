using StockEmailSystem.DBAccessor.Contracts;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.DBAccessor.Services;

public sealed class DbAccessorService : IDbAccessorService
{
    private readonly IUserRepository _userRepository;
    private readonly IUserJobRepository _userJobRepository;
    private readonly IServiceCatalogRepository _serviceCatalogRepository;
    private readonly IDataSourceRepository _dataSourceRepository;

    public DbAccessorService(
        IUserRepository userRepository,
        IUserJobRepository userJobRepository,
        IServiceCatalogRepository serviceCatalogRepository,
        IDataSourceRepository dataSourceRepository)
    {
        _userRepository = userRepository;
        _userJobRepository = userJobRepository;
        _serviceCatalogRepository = serviceCatalogRepository;
        _dataSourceRepository = dataSourceRepository;
    }

    public async Task<IReadOnlyList<UserDto>> GetAllUsersAsync(CancellationToken cancellationToken = default)
    {
        var users = await _userRepository.GetAllAsync(cancellationToken);
        return users.Select(UserDto.FromEntity).ToList();
    }

    public async Task<UserDto?> GetUserByUuidAsync(Guid uuid, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByUuidAsync(uuid, cancellationToken);
        return user is null ? null : UserDto.FromEntity(user);
    }

    public async Task<Result<UserDto>> CreateUserAsync(
        CreateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = ValidateUser(request.UserName, request.Email);
        if (validation.IsFailure)
        {
            return Result.Failure<UserDto>(validation.Error!);
        }

        var (userName, email) = validation.Value;
        var entity = new User
        {
            Uuid = Guid.NewGuid(),
            UserName = userName,
            Email = email
        };

        var created = await _userRepository.AddAsync(entity, cancellationToken);
        return Result.Success(UserDto.FromEntity(created));
    }

    public async Task<Result<UserDto?>> UpdateUserAsync(
        Guid uuid,
        UpdateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        var existing = await _userRepository.GetByUuidAsync(uuid, cancellationToken);
        if (existing is null)
        {
            return Result.Success<UserDto?>(null);
        }

        var validation = ValidateUser(request.UserName, request.Email);
        if (validation.IsFailure)
        {
            return Result.Failure<UserDto?>(validation.Error!);
        }

        var (userName, email) = validation.Value;
        existing.UserName = userName;
        existing.Email = email;

        var updated = await _userRepository.UpdateAsync(existing, cancellationToken);
        return Result.Success<UserDto?>(UserDto.FromEntity(updated));
    }

    public Task<bool> DeleteUserAsync(Guid uuid, CancellationToken cancellationToken = default) =>
        _userRepository.DeleteAsync(uuid, cancellationToken);

    public async Task<IReadOnlyList<UserJobDto>?> GetUserJobsAsync(
        Guid userUuid,
        CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByUuidAsync(userUuid, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var jobs = await _userJobRepository.GetByUserUuidAsync(userUuid, cancellationToken);
        return jobs.Select(UserJobDto.FromEntity).ToList();
    }

    public async Task<Result<UserJobDto?>> CreateUserJobAsync(
        Guid userUuid,
        CreateUserJobRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByUuidAsync(userUuid, cancellationToken);
        if (user is null)
        {
            return Result.Success<UserJobDto?>(null);
        }

        var slotResult = TriggerTimeSlot.Create(request.TriggerTimeStamp);
        if (slotResult.IsFailure)
        {
            return Result.Failure<UserJobDto?>(slotResult.Error!);
        }

        var job = new UserJob
        {
            JobId = Guid.NewGuid(),
            Uuid = userUuid,
            TriggerTimeStamp = slotResult.Value.Value
        };

        var created = await _userJobRepository.AddAsync(job, cancellationToken);
        return Result.Success<UserJobDto?>(UserJobDto.FromEntity(created));
    }

    public async Task<Result<UserJobDto?>> UpdateUserJobAsync(
        Guid userUuid,
        Guid jobId,
        UpdateUserJobRequest request,
        CancellationToken cancellationToken = default)
    {
        var existing = await _userJobRepository.GetByJobIdAsync(jobId, cancellationToken);
        if (existing is null || existing.Uuid != userUuid)
        {
            return Result.Success<UserJobDto?>(null);
        }

        var slotResult = TriggerTimeSlot.Create(request.TriggerTimeStamp);
        if (slotResult.IsFailure)
        {
            return Result.Failure<UserJobDto?>(slotResult.Error!);
        }

        existing.TriggerTimeStamp = slotResult.Value.Value;
        var updated = await _userJobRepository.UpdateAsync(existing, cancellationToken);
        return Result.Success<UserJobDto?>(UserJobDto.FromEntity(updated));
    }

    public Task<bool> DeleteUserJobAsync(Guid userUuid, Guid jobId, CancellationToken cancellationToken = default) =>
        _userJobRepository.DeleteAsync(userUuid, jobId, cancellationToken);

    public async Task<IReadOnlyList<UserSelectedServiceDto>?> GetSelectedServicesAsync(
        Guid userUuid,
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var job = await _userJobRepository.GetByJobIdAsync(jobId, cancellationToken);
        if (job is null || job.Uuid != userUuid)
        {
            return null;
        }

        return job.SelectedServices
            .OrderBy(s => s.Service, StringComparer.OrdinalIgnoreCase)
            .Select(UserSelectedServiceDto.FromEntity)
            .ToList();
    }

    public async Task<Result<UserSelectedServiceDto?>> AddSelectedServiceAsync(
        Guid userUuid,
        Guid jobId,
        AddSelectedServiceRequest request,
        CancellationToken cancellationToken = default)
    {
        var job = await _userJobRepository.GetByJobIdAsync(jobId, cancellationToken);
        if (job is null || job.Uuid != userUuid)
        {
            return Result.Success<UserSelectedServiceDto?>(null);
        }

        var serviceNameResult = ServiceName.Create(request.Service);
        if (serviceNameResult.IsFailure)
        {
            return Result.Failure<UserSelectedServiceDto?>(serviceNameResult.Error!);
        }

        var serviceKey = serviceNameResult.Value.Value;
        var catalogItem = await _serviceCatalogRepository.GetByNameAsync(serviceKey, cancellationToken);
        if (catalogItem is null)
        {
            return Result.Failure<UserSelectedServiceDto?>(
                $"Service '{serviceKey}' is not registered in the internal services catalog.");
        }

        var existing = await _userJobRepository.GetSelectedServiceAsync(userUuid, jobId, serviceKey, cancellationToken);
        if (existing is not null)
        {
            return Result.Failure<UserSelectedServiceDto?>(
                $"Service '{serviceKey}' is already selected for job '{jobId}'.");
        }

        var created = await _userJobRepository.AddSelectedServiceAsync(
            new UserSelectedService
            {
                Uuid = userUuid,
                JobId = jobId,
                Service = serviceKey
            },
            cancellationToken);

        return Result.Success<UserSelectedServiceDto?>(UserSelectedServiceDto.FromEntity(created));
    }

    public async Task<bool> DeleteSelectedServiceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        CancellationToken cancellationToken = default)
    {
        var normalized = ServiceName.Create(service);
        if (normalized.IsFailure)
        {
            return false;
        }

        return await _userJobRepository.DeleteSelectedServiceAsync(
            userUuid,
            jobId,
            normalized.Value.Value,
            cancellationToken);
    }

    public async Task<IReadOnlyList<UserSelectedSourceDto>?> GetSelectedSourcesAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        CancellationToken cancellationToken = default)
    {
        var normalized = ServiceName.Create(service);
        if (normalized.IsFailure)
        {
            return null;
        }

        var selectedService = await _userJobRepository.GetSelectedServiceAsync(
            userUuid,
            jobId,
            normalized.Value.Value,
            cancellationToken);
        if (selectedService is null)
        {
            return null;
        }

        return selectedService.SelectedSources
            .OrderBy(s => s.DataSource, StringComparer.OrdinalIgnoreCase)
            .Select(UserSelectedSourceDto.FromEntity)
            .ToList();
    }

    public async Task<Result<UserSelectedSourceDto?>> AddSelectedSourceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        AddSelectedSourceRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedService = ServiceName.Create(service);
        if (normalizedService.IsFailure)
        {
            return Result.Failure<UserSelectedSourceDto?>(normalizedService.Error!);
        }

        var serviceKey = normalizedService.Value.Value;
        var selectedService = await _userJobRepository.GetSelectedServiceAsync(
            userUuid,
            jobId,
            serviceKey,
            cancellationToken);
        if (selectedService is null)
        {
            return Result.Success<UserSelectedSourceDto?>(null);
        }

        var canonicalSource = DataSourceIds.NormalizeCanonical(request.DataSource);
        if (canonicalSource is null)
        {
            return Result.Failure<UserSelectedSourceDto?>(
                $"Unknown dataSource '{request.DataSource}'. Valid sources: {string.Join(", ", DataSourceIds.All)}.");
        }

        var dataSourceInfo = await _dataSourceRepository.GetByNameAsync(canonicalSource, cancellationToken);
        if (dataSourceInfo is null)
        {
            return Result.Failure<UserSelectedSourceDto?>(
                $"DataSource '{canonicalSource}' is not registered in the datasources table.");
        }

        var catalogItem = await _serviceCatalogRepository.GetByNameAsync(serviceKey, cancellationToken);
        if (catalogItem is null || !catalogItem.AcceptsDataSource(canonicalSource))
        {
            return Result.Failure<UserSelectedSourceDto?>(
                $"DataSource '{canonicalSource}' is not legal for service '{serviceKey}'.");
        }

        var existing = await _userJobRepository.GetSelectedSourceAsync(
            userUuid,
            jobId,
            serviceKey,
            canonicalSource,
            cancellationToken);
        if (existing is not null)
        {
            return Result.Failure<UserSelectedSourceDto?>(
                $"DataSource '{canonicalSource}' is already selected for service '{serviceKey}' on job '{jobId}'.");
        }

        var created = await _userJobRepository.AddSelectedSourceAsync(
            new UserSelectedSource
            {
                Uuid = userUuid,
                JobId = jobId,
                Service = serviceKey,
                DataSource = canonicalSource
            },
            cancellationToken);

        return Result.Success<UserSelectedSourceDto?>(UserSelectedSourceDto.FromEntity(created));
    }

    public async Task<bool> DeleteSelectedSourceAsync(
        Guid userUuid,
        Guid jobId,
        string service,
        string dataSource,
        CancellationToken cancellationToken = default)
    {
        var normalizedService = ServiceName.Create(service);
        var canonicalSource = DataSourceIds.NormalizeCanonical(dataSource);
        if (normalizedService.IsFailure || canonicalSource is null)
        {
            return false;
        }

        return await _userJobRepository.DeleteSelectedSourceAsync(
            userUuid,
            jobId,
            normalizedService.Value.Value,
            canonicalSource,
            cancellationToken);
    }

    public async Task<IReadOnlyList<DataSourceSummaryDto>> GetAvailableDataSourcesAsync(
        CancellationToken cancellationToken = default)
    {
        var sources = await _dataSourceRepository.GetAllAsync(cancellationToken);
        return sources.Select(s => new DataSourceSummaryDto(s.DataSource)).ToList();
    }

    private static Result<(string UserName, string Email)> ValidateUser(string? rawUserName, string? rawEmail)
    {
        if (string.IsNullOrWhiteSpace(rawUserName))
        {
            return Result.Failure<(string, string)>("username cannot be empty.");
        }

        var emailResult = EmailAddressValidator.NormalizeAndValidate(rawEmail);
        if (emailResult.IsFailure)
        {
            return Result.Failure<(string, string)>(emailResult.Error!);
        }

        return Result.Success((rawUserName.Trim(), emailResult.Value));
    }
}
