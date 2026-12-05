using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.UserConfig.Contracts;

namespace StockEmailSystem.UserConfig.Services;

/// <summary>
/// Implements subscriber digest job lifecycle and atomic batch Confirm saves.
/// </summary>
public sealed class JobFactoryService : IJobFactoryService
{
    private readonly IUserJobRepository _userJobRepository;
    private readonly IServiceCatalogRepository _serviceCatalogRepository;
    private readonly IEmailQueueRepository _emailQueueRepository;
    private readonly TimeProvider _timeProvider;

    public JobFactoryService(
        IUserJobRepository userJobRepository,
        IServiceCatalogRepository serviceCatalogRepository,
        IEmailQueueRepository emailQueueRepository,
        TimeProvider timeProvider)
    {
        _userJobRepository = userJobRepository;
        _serviceCatalogRepository = serviceCatalogRepository;
        _emailQueueRepository = emailQueueRepository;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<DigestJobDto>> GetJobsForUserAsync(
        Guid userUuid,
        CancellationToken cancellationToken = default)
    {
        var jobs = await _userJobRepository.GetByUserUuidAsync(userUuid, cancellationToken);
        return jobs.Select(MapToDto).ToList();
    }

    public async Task<JobFactoryOutcome<DigestJobDto>> CreateJobAsync(
        Guid userUuid,
        CreateDigestJobRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var slotResult = TriggerTimeSlot.Create(request.TriggerTimeStamp);
        if (slotResult.IsFailure)
        {
            return JobFactoryOutcome<DigestJobDto>.ValidationError(slotResult.Error ?? "Invalid time slot.");
        }

        var normalizedDisplayName = NormalizeDisplayName(request.DisplayName);
        var requestedSelections = request.SelectedServices ?? [];
        var validation = await ValidateSelectionsAsync(
            requestedSelections,
            existingServiceNames: new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            cancellationToken);

        if (validation.IsFailure)
        {
            return JobFactoryOutcome<DigestJobDto>.ValidationError(validation.Error ?? "Invalid service or source selection.");
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var jobId = Guid.NewGuid();
        var newJob = new UserJob
        {
            JobId = jobId,
            Uuid = userUuid,
            TriggerTimeStamp = slotResult.Value.Value,
            DisplayName = normalizedDisplayName,
            IsEnabled = request.IsEnabled,
            UpdatedAtUtc = nowUtc
        };

        await _userJobRepository.AddAsync(newJob, cancellationToken);

        if (validation.Value.Count > 0)
        {
            var saved = await _userJobRepository.ReplaceJobSelectionsAtomicAsync(
                userUuid,
                jobId,
                slotResult.Value.Value,
                normalizedDisplayName,
                request.IsEnabled,
                validation.Value,
                cancellationToken);

            return saved is not null
                ? JobFactoryOutcome<DigestJobDto>.Success(MapToDto(saved))
                : JobFactoryOutcome<DigestJobDto>.NotFound("Created job could not be reloaded.");
        }

        var reloaded = await _userJobRepository.GetByUserAndJobIdAsync(userUuid, jobId, cancellationToken);
        return JobFactoryOutcome<DigestJobDto>.Success(MapToDto(reloaded ?? newJob));
    }

    public async Task<JobFactoryOutcome<DigestJobDto>> ConfirmSaveJobAsync(
        Guid userUuid,
        Guid jobId,
        UpdateDigestJobRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var existingJob = await _userJobRepository.GetByUserAndJobIdAsync(userUuid, jobId, cancellationToken);
        if (existingJob is null)
        {
            return JobFactoryOutcome<DigestJobDto>.NotFound($"Digest job '{jobId}' was not found.");
        }

        var slotResult = TriggerTimeSlot.Create(request.TriggerTimeStamp);
        if (slotResult.IsFailure)
        {
            return JobFactoryOutcome<DigestJobDto>.ValidationError(slotResult.Error ?? "Invalid time slot.");
        }

        var existingServiceNames = existingJob.SelectedServices
            .Select(s => s.Service)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var requestedSelections = request.SelectedServices ?? [];
        var validation = await ValidateSelectionsAsync(
            requestedSelections,
            existingServiceNames,
            cancellationToken);

        if (validation.IsFailure)
        {
            return JobFactoryOutcome<DigestJobDto>.ValidationError(validation.Error ?? "Invalid service or source selection.");
        }

        var normalizedDisplayName = NormalizeDisplayName(request.DisplayName);
        var updatedJob = await _userJobRepository.ReplaceJobSelectionsAtomicAsync(
            userUuid,
            jobId,
            slotResult.Value.Value,
            normalizedDisplayName,
            request.IsEnabled,
            validation.Value,
            cancellationToken);

        if (updatedJob is null)
        {
            return JobFactoryOutcome<DigestJobDto>.NotFound($"Digest job '{jobId}' was not found.");
        }

        // Invalidate any stale unsent pre-rendered email_queue entries for this job.
        await _emailQueueRepository.CancelUnsentForJobAsync(jobId, etDate: null, cancellationToken);

        return JobFactoryOutcome<DigestJobDto>.Success(MapToDto(updatedJob));
    }

    public async Task<JobFactoryOutcome<DigestJobDto>> UpdateServiceOrderAsync(
        Guid userUuid,
        Guid jobId,
        UpdateServiceOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var existingJob = await _userJobRepository.GetByUserAndJobIdAsync(userUuid, jobId, cancellationToken);
        if (existingJob is null)
        {
            return JobFactoryOutcome<DigestJobDto>.NotFound($"Digest job '{jobId}' was not found.");
        }

        if (request.OrderedServices is null || request.OrderedServices.Count == 0)
        {
            return JobFactoryOutcome<DigestJobDto>.ValidationError("orderedServices cannot be empty.");
        }

        var normalizedOrder = new List<string>(request.OrderedServices.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var existingServices = existingJob.SelectedServices
            .Select(s => s.Service)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var rawService in request.OrderedServices)
        {
            var parsed = ServiceName.Create(rawService);
            if (parsed.IsFailure)
            {
                return JobFactoryOutcome<DigestJobDto>.ValidationError(parsed.Error ?? "Invalid service identifier.");
            }

            if (!seen.Add(parsed.Value.Value))
            {
                return JobFactoryOutcome<DigestJobDto>.ValidationError(
                    $"Duplicate service '{parsed.Value.Value}' in orderedServices.");
            }

            if (!existingServices.Contains(parsed.Value.Value))
            {
                return JobFactoryOutcome<DigestJobDto>.ValidationError(
                    $"Service '{parsed.Value.Value}' is not selected on job '{jobId}'.");
            }

            normalizedOrder.Add(parsed.Value.Value);
        }

        var updated = await _userJobRepository.UpdateServiceDisplayOrderAsync(
            userUuid,
            jobId,
            normalizedOrder,
            cancellationToken);

        if (!updated)
        {
            return JobFactoryOutcome<DigestJobDto>.NotFound($"Digest job '{jobId}' was not found.");
        }

        var reloaded = await _userJobRepository.GetByUserAndJobIdAsync(userUuid, jobId, cancellationToken);
        return reloaded is not null
            ? JobFactoryOutcome<DigestJobDto>.Success(MapToDto(reloaded))
            : JobFactoryOutcome<DigestJobDto>.NotFound($"Digest job '{jobId}' was not found.");
    }

    public async Task<JobFactoryOutcome<bool>> DeleteJobAsync(
        Guid userUuid,
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var existingJob = await _userJobRepository.GetByUserAndJobIdAsync(userUuid, jobId, cancellationToken);
        if (existingJob is null)
        {
            return JobFactoryOutcome<bool>.NotFound($"Digest job '{jobId}' was not found.");
        }

        await _emailQueueRepository.CancelUnsentForJobAsync(jobId, etDate: null, cancellationToken);
        var deleted = await _userJobRepository.DeleteAsync(userUuid, jobId, cancellationToken);

        return deleted
            ? JobFactoryOutcome<bool>.Success(true)
            : JobFactoryOutcome<bool>.NotFound($"Digest job '{jobId}' was not found.");
    }

    private async Task<Result<IReadOnlyList<JobServiceSelectionInput>>> ValidateSelectionsAsync(
        IReadOnlyList<DigestServiceSelectionInputDto> requestedSelections,
        HashSet<string> existingServiceNames,
        CancellationToken cancellationToken)
    {
        if (requestedSelections.Count == 0)
        {
            return Result.Success<IReadOnlyList<JobServiceSelectionInput>>([]);
        }

        var catalogItems = await _serviceCatalogRepository.GetAllWithAllowedSourcesAsync(cancellationToken);
        var catalogByName = catalogItems.ToDictionary(s => s.Service, StringComparer.OrdinalIgnoreCase);

        var normalizedInputs = new List<JobServiceSelectionInput>(requestedSelections.Count);
        var seenServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < requestedSelections.Count; index++)
        {
            var item = requestedSelections[index];
            var serviceResult = ServiceName.Create(item.Service);
            if (serviceResult.IsFailure)
            {
                return Result.Failure<IReadOnlyList<JobServiceSelectionInput>>(serviceResult.Error ?? "Invalid service identifier.");
            }

            var serviceKey = serviceResult.Value.Value;
            if (!seenServices.Add(serviceKey))
            {
                return Result.Failure<IReadOnlyList<JobServiceSelectionInput>>(
                    $"Duplicate service '{serviceKey}' is not allowed on the same digest job.");
            }

            if (!catalogByName.TryGetValue(serviceKey, out var catalogItem))
            {
                return Result.Failure<IReadOnlyList<JobServiceSelectionInput>>(
                    $"Service '{serviceKey}' does not exist in the catalog.");
            }

            // Locked Decision #6: Allow keeping (or removing) an already-saved retired service,
            // but reject newly adding any service where public_services.is_active == false.
            var isRetired = catalogItem.PublicCatalog is { IsActive: false };
            if (isRetired && !existingServiceNames.Contains(serviceKey))
            {
                return Result.Failure<IReadOnlyList<JobServiceSelectionInput>>(
                    $"Service '{serviceKey}' is retired and cannot be newly added.");
            }

            if (item.DataSources is null || item.DataSources.Count == 0)
            {
                return Result.Failure<IReadOnlyList<JobServiceSelectionInput>>(
                    $"Service '{serviceKey}' must have at least one legal data source selected.");
            }

            var canonicalSources = new List<string>(item.DataSources.Count);
            var seenSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var rawSource in item.DataSources)
            {
                var canonicalSource = DataSourceIds.NormalizeCanonical(rawSource);
                if (canonicalSource is null)
                {
                    return Result.Failure<IReadOnlyList<JobServiceSelectionInput>>(
                        $"Unknown data source '{rawSource}' for service '{serviceKey}'.");
                }

                if (!catalogItem.AcceptsDataSource(canonicalSource))
                {
                    return Result.Failure<IReadOnlyList<JobServiceSelectionInput>>(
                        $"Data source '{canonicalSource}' is not allowed for service '{serviceKey}'.");
                }

                if (seenSources.Add(canonicalSource))
                {
                    canonicalSources.Add(canonicalSource);
                }
            }

            canonicalSources.Sort(StringComparer.OrdinalIgnoreCase);
            var displayOrder = item.DisplayOrder >= 0 ? item.DisplayOrder : index;
            normalizedInputs.Add(new JobServiceSelectionInput(serviceKey, displayOrder, canonicalSources));
        }

        // Re-normalize contiguous 0..N-1 display order preserving requested order
        var ordered = normalizedInputs
            .OrderBy(x => x.DisplayOrder)
            .Select((x, idx) => x with { DisplayOrder = idx })
            .ToList();

        return Result.Success<IReadOnlyList<JobServiceSelectionInput>>(ordered);
    }

    private static string? NormalizeDisplayName(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return null;
        }

        var trimmed = displayName.Trim();
        return trimmed.Length > 128 ? trimmed[..128] : trimmed;
    }

    public static DigestJobDto MapToDto(UserJob job)
    {
        var services = job.SelectedServices
            .OrderBy(s => s.DisplayOrder)
            .ThenBy(s => s.Service, StringComparer.OrdinalIgnoreCase)
            .Select(s => new DigestServiceSelectionDto(
                Service: s.Service,
                DisplayOrder: s.DisplayOrder,
                DataSources: s.SelectedSources
                    .Select(src => src.DataSource)
                    .OrderBy(src => src, StringComparer.OrdinalIgnoreCase)
                    .ToList()))
            .ToList();

        return new DigestJobDto(
            JobId: job.JobId,
            TriggerTimeStamp: job.TriggerTimeStamp,
            DisplayName: job.DisplayName,
            IsEnabled: job.IsEnabled,
            UpdatedAtUtc: job.UpdatedAtUtc,
            SelectedServices: services);
    }
}
