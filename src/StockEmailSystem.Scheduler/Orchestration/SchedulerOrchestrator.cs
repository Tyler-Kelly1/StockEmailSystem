using Microsoft.Extensions.Logging;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.Scheduler.Orchestration;

/// <summary>
/// Coordinates the 1st (Data Source Cache hit -> DataBuilder) and 2nd (Cache miss -> DataService) paths
/// defined in diagrams/StockMailSystemV2.drawio.
/// </summary>
public sealed class SchedulerOrchestrator : ISchedulerOrchestrator
{
    private readonly IDataSourceCache _dataSourceCache;
    private readonly IDataBuilderOrchestrator _dataBuilderOrchestrator;
    private readonly IDataServiceOrchestrator _dataServiceOrchestrator;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SchedulerOrchestrator> _logger;

    public SchedulerOrchestrator(
        IDataSourceCache dataSourceCache,
        IDataBuilderOrchestrator dataBuilderOrchestrator,
        IDataServiceOrchestrator dataServiceOrchestrator,
        TimeProvider timeProvider,
        ILogger<SchedulerOrchestrator> logger)
    {
        _dataSourceCache = dataSourceCache;
        _dataBuilderOrchestrator = dataBuilderOrchestrator;
        _dataServiceOrchestrator = dataServiceOrchestrator;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<Result<ScheduleExecutionResult>> TriggerUserJobAsync(
        UserJob userJob,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userJob);

        var normalizedUserName = string.IsNullOrWhiteSpace(userJob.User?.UserName)
            ? null
            : userJob.User.UserName.Trim();

        var emailValidation = EmailAddressValidator.NormalizeAndValidate(userJob.User?.Email);
        if (emailValidation.IsFailure)
        {
            _logger.LogWarning(
                "Rejected scheduler trigger for JobId {JobId} due to invalid email: {Error}",
                userJob.JobId,
                emailValidation.Error);
            return Result.Failure<ScheduleExecutionResult>(emailValidation.Error!);
        }

        var selections = new List<ServiceSourceSelection>();
        foreach (var selectedService in userJob.SelectedServices.OrderBy(s => s.Service, StringComparer.OrdinalIgnoreCase))
        {
            var serviceNameResult = ServiceName.Create(selectedService.Service);
            if (serviceNameResult.IsFailure)
            {
                return Result.Failure<ScheduleExecutionResult>(serviceNameResult.Error!);
            }

            var sources = selectedService.SelectedSources
                .Select(s => s.DataSource)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();

            if (sources.Count == 0)
            {
                _logger.LogWarning(
                    "Skipping service '{Service}' on JobId {JobId} because no data sources are selected.",
                    serviceNameResult.Value.Value,
                    userJob.JobId);
                continue;
            }

            selections.Add(ServiceSourceSelection.Create(serviceNameResult.Value, sources));
        }

        if (selections.Count == 0)
        {
            return Result.Failure<ScheduleExecutionResult>(
                $"Job '{userJob.JobId}' has no selected services with active data sources.");
        }

        var correlationId = Guid.NewGuid();
        var triggeredAtUtc = _timeProvider.GetUtcNow();

        _logger.LogInformation(
            "Scheduler triggered (CorrelationId: {CorrelationId}, User: {UserName}, JobId: {JobId}, Slot: {EtDate} {Slot} ET) for {Count} service combination(s).",
            correlationId,
            normalizedUserName ?? "default",
            userJob.JobId,
            etDate.ToString("yyyy-MM-dd"),
            timeSlot.Value,
            selections.Count);

        // 1st Path: Check Data Source Cache existence for (Service, CanonicalSources, EtDate + TimeSlot)
        var partition = await _dataSourceCache.PartitionServiceRequestsAsync(
            etDate,
            timeSlot,
            selections,
            cancellationToken);

        var executionResult = new ScheduleExecutionResult(
            CorrelationId: correlationId,
            UserUuid: userJob.Uuid,
            JobId: userJob.JobId,
            TriggeredAtUtc: triggeredAtUtc,
            EtDate: etDate,
            TimeSlot: timeSlot,
            RequestedSelections: selections,
            FirstPathCachedSelections: partition.CachedSelections,
            SecondPathDispatchedSelections: partition.MissingSelections,
            RecipientUserName: normalizedUserName,
            RecipientEmail: emailValidation.Value);

        // Register schedule in DataBuilder first (pulls Path 1st hits from Data Source Cache and awaits Path 2nd signal)
        await _dataBuilderOrchestrator.InitializeScheduleAsync(executionResult, cancellationToken);

        // 2nd Path: Dispatch cache misses to DataService
        if (partition.MissingSelections.Count > 0)
        {
            _logger.LogInformation(
                "[Path 2nd] Dispatching {MissingCount} cache miss(es) to DataService for CorrelationId {CorrelationId}.",
                partition.MissingSelections.Count,
                correlationId);

            try
            {
                await _dataServiceOrchestrator.EnqueueMissingRequestsAsync(
                    correlationId,
                    etDate,
                    timeSlot,
                    partition.MissingSelections,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                await _dataBuilderOrchestrator.FailScheduleAsync(
                    correlationId,
                    ex.Message,
                    CancellationToken.None);
                throw;
            }
        }

        return Result.Success(executionResult);
    }
}
