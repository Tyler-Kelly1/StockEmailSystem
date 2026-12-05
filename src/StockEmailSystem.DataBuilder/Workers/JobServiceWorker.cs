using Microsoft.Extensions.Logging;
using StockEmailSystem.DataService.Abstractions;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Email;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;
using StockEmailSystem.EmailFactory.Rendering;

namespace StockEmailSystem.DataBuilder.Workers;

/// <summary>
/// Stateless V3 worker implementing "1 Job Service = 1 Job = 1 Email".
/// Owns data_combination_cache PG LOCK GATE leases, invokes DataServiceResolver on cache miss,
/// handles async webhook yield/waiter attachment, degrades gracefully on partial failures,
/// renders MIME in-worker via MimeDigestBuilder (zero AWS SDK), and writes to public.email_queue.
/// </summary>
public sealed class JobServiceWorker : IJobServiceWorker
{
    private static readonly TimeSpan CombinationLeaseDuration = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan CombinationFailureCooldown = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan CombinationPollBudget = TimeSpan.FromSeconds(30);
    private static readonly int[] PollBackoffMilliseconds = [250, 500, 1000, 2000];

    private readonly IUserJobRepository _userJobRepository;
    private readonly IDistributedDataCache _distributedCache;
    private readonly IDataServiceResolver _dataServiceResolver;
    private readonly IWebhookRunStore _webhookRunStore;
    private readonly IMimeDigestBuilder _mimeDigestBuilder;
    private readonly IEmailQueueRepository _emailQueueRepository;
    private readonly IPromptVersionProvider _promptVersionProvider;
    private readonly IJobEnqueuer _jobEnqueuer;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<JobServiceWorker> _logger;

    public JobServiceWorker(
        IUserJobRepository userJobRepository,
        IDistributedDataCache distributedCache,
        IDataServiceResolver dataServiceResolver,
        IWebhookRunStore webhookRunStore,
        IMimeDigestBuilder mimeDigestBuilder,
        IEmailQueueRepository emailQueueRepository,
        IPromptVersionProvider promptVersionProvider,
        IJobEnqueuer jobEnqueuer,
        TimeProvider timeProvider,
        ILogger<JobServiceWorker> logger)
    {
        _userJobRepository = userJobRepository;
        _distributedCache = distributedCache;
        _dataServiceResolver = dataServiceResolver;
        _webhookRunStore = webhookRunStore;
        _mimeDigestBuilder = mimeDigestBuilder;
        _emailQueueRepository = emailQueueRepository;
        _promptVersionProvider = promptVersionProvider;
        _jobEnqueuer = jobEnqueuer;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<JobWorkerExecutionResult> ExecuteUserJobAsync(
        Guid jobId,
        DateOnly etDate,
        string timeSlot,
        Guid correlationId,
        bool releaseImmediately = false,
        CancellationToken cancellationToken = default)
    {
        var slotResult = TriggerTimeSlot.Create(timeSlot);
        if (slotResult.IsFailure)
        {
            return new JobWorkerExecutionResult(
                JobId: jobId,
                EtDate: etDate,
                TimeSlot: TriggerTimeSlot.AllSlots[0],
                CorrelationId: correlationId,
                Outcome: JobWorkerOutcomeKind.Failed,
                Message: slotResult.Error);
        }

        var slot = slotResult.Value;
        var job = await _userJobRepository.GetByJobIdAsync(jobId, cancellationToken);
        if (job is null)
        {
            _logger.LogWarning("[JobWorker] JobId {JobId} no longer exists; skipping.", jobId);
            return new JobWorkerExecutionResult(jobId, etDate, slot, correlationId, JobWorkerOutcomeKind.Skipped, Message: "Job not found.");
        }

        if (!job.IsEnabled)
        {
            _logger.LogInformation("[JobWorker] JobId {JobId} is disabled; skipping.", jobId);
            return new JobWorkerExecutionResult(jobId, etDate, slot, correlationId, JobWorkerOutcomeKind.Skipped, Message: "Job is disabled.");
        }

        var recipientEmail = job.User?.Email?.Trim();
        if (string.IsNullOrWhiteSpace(recipientEmail) || EmailAddressValidator.NormalizeAndValidate(recipientEmail).IsFailure)
        {
            _logger.LogWarning("[JobWorker] JobId {JobId} has no valid recipient email; skipping.", jobId);
            return new JobWorkerExecutionResult(jobId, etDate, slot, correlationId, JobWorkerOutcomeKind.Skipped, Message: "Recipient email is missing or invalid.");
        }

        var selections = BuildOrderedSelections(job);
        if (selections.Count == 0)
        {
            _logger.LogInformation("[JobWorker] JobId {JobId} has no active service/source selections; skipping.", jobId);
            return new JobWorkerExecutionResult(jobId, etDate, slot, correlationId, JobWorkerOutcomeKind.Skipped, Message: "No selected services or sources.");
        }

        var workerId = $"{Environment.MachineName}:{Guid.NewGuid():N}";
        var serviceBlocks = new List<ServiceDigestBlock>(selections.Count);
        var pendingWebhookRunIds = new HashSet<string>(StringComparer.Ordinal);
        var cacheHits = 0;
        var enrichedCount = 0;
        var degradedCount = 0;

        foreach (var selection in selections)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var promptHash = _promptVersionProvider.ComputeCombinationPromptHash(selection.CanonicalDataSources);
            var blockOutcome = await ResolveCombinationBlockAsync(
                selection,
                etDate,
                slot,
                correlationId,
                promptHash,
                workerId,
                cancellationToken);

            if (blockOutcome.PendingWebhookRunIds is { Count: > 0 })
            {
                foreach (var runId in blockOutcome.PendingWebhookRunIds)
                {
                    pendingWebhookRunIds.Add(runId);
                }

                continue;
            }

            if (blockOutcome.Block is not null)
            {
                serviceBlocks.Add(blockOutcome.Block);
                if (blockOutcome.WasCacheHit)
                {
                    cacheHits++;
                }
                else if (!blockOutcome.Block.IsUnavailable)
                {
                    enrichedCount++;
                }

                if (blockOutcome.Block.DegradedSources is { Count: > 0 } || blockOutcome.Block.IsUnavailable)
                {
                    degradedCount++;
                }
            }
        }

        // If any selection is awaiting asynchronous webhooks, attach durable waiters and yield cleanly.
        if (pendingWebhookRunIds.Count > 0)
        {
            var nowUtc = _timeProvider.GetUtcNow();
            foreach (var runId in pendingWebhookRunIds)
            {
                await _webhookRunStore.AttachWaiterAsync(
                    new WebhookJobWaiter
                    {
                        WaiterId = Guid.NewGuid(),
                        RunId = runId,
                        JobId = jobId,
                        EtDate = etDate,
                        TimeSlot = slot.Value,
                        CorrelationId = correlationId,
                        ReleaseImmediately = releaseImmediately,
                        CreatedAtUtc = nowUtc
                    },
                    cancellationToken);
            }

            // Guard against the tiny race where all waited runs completed just before waiter rows were inserted.
            var allAlreadyTerminal = true;
            foreach (var runId in pendingWebhookRunIds)
            {
                var currentRun = await _webhookRunStore.GetByRunIdAsync(runId, cancellationToken);
                if (currentRun is null || currentRun.Status == WebhookRunStatus.AwaitingWebhook)
                {
                    allAlreadyTerminal = false;
                    break;
                }
            }

            if (allAlreadyTerminal)
            {
                _logger.LogInformation(
                    "[JobWorker] All {Count} waited webhook run(s) completed during attachment for JobId {JobId}; re-enqueuing immediately.",
                    pendingWebhookRunIds.Count,
                    jobId);
                _jobEnqueuer.EnqueueUserJob(jobId, etDate, slot.Value, correlationId, releaseImmediately);
            }
            else
            {
                _logger.LogInformation(
                    "[JobWorker] JobId {JobId} yielded cleanly awaiting {Count} webhook run(s): [{RunIds}].",
                    jobId,
                    pendingWebhookRunIds.Count,
                    string.Join(", ", pendingWebhookRunIds));
            }

            return new JobWorkerExecutionResult(
                JobId: jobId,
                EtDate: etDate,
                TimeSlot: slot,
                CorrelationId: correlationId,
                Outcome: JobWorkerOutcomeKind.AwaitingWebhooks,
                RenderedServiceCount: 0,
                DegradedServiceCount: 0,
                Message: $"Awaiting {pendingWebhookRunIds.Count} webhook run(s).");
        }

        // Graceful degradation policy: if ALL services failed, do NOT queue an empty email.
        var availableBlocks = serviceBlocks.Where(b => !b.IsUnavailable).ToList();
        if (availableBlocks.Count == 0)
        {
            _logger.LogError(
                "[JobWorker] All {Count} service(s) failed for JobId {JobId} @ {EtDate} {Slot} ET; failing job without queuing an empty email.",
                serviceBlocks.Count,
                jobId,
                etDate,
                slot.Value);

            return new JobWorkerExecutionResult(
                JobId: jobId,
                EtDate: etDate,
                TimeSlot: slot,
                CorrelationId: correlationId,
                Outcome: JobWorkerOutcomeKind.Failed,
                RenderedServiceCount: 0,
                DegradedServiceCount: serviceBlocks.Count,
                Message: "All selected services were unavailable; digest email was not queued.");
        }

        var generatedAtUtc = _timeProvider.GetUtcNow();
        var executiveSummary = BuildExecutiveSummary(serviceBlocks, slot, cacheHits, enrichedCount);

        var digestPayload = new DigestEmailPayload(
            CorrelationId: correlationId,
            GeneratedAtUtc: generatedAtUtc,
            EtDate: etDate,
            TimeSlot: slot,
            ServiceBlocks: serviceBlocks,
            ExecutiveSummary: executiveSummary,
            RecipientUserName: job.User?.UserName,
            RecipientEmail: recipientEmail,
            JobId: job.JobId,
            UserUuid: job.Uuid);

        var rendered = await _mimeDigestBuilder.RenderToRawMimeAsync(digestPayload, cancellationToken);
        var releaseAtUtc = ComputeSlotReleaseUtc(etDate, slot);

        var queueItem = new EmailQueueItem
        {
            QueueId = Guid.NewGuid(),
            JobId = job.JobId,
            UserUuid = job.Uuid,
            EtDate = etDate,
            TimeSlot = slot.Value,
            Status = EmailQueueStatus.Queued,
            RecipientEmail = recipientEmail,
            Subject = rendered.Subject,
            RawMime = rendered.RawMime,
            ServiceCount = serviceBlocks.Count,
            IsDegraded = degradedCount > 0,
            ReleaseAtUtc = releaseAtUtc,
            CreatedAtUtc = generatedAtUtc,
            UpdatedAtUtc = generatedAtUtc
        };

        var upsertResult = await _emailQueueRepository.UpsertQueuedAsync(
            queueItem,
            releaseImmediatelyRequested: releaseImmediately,
            cancellationToken);

        if (upsertResult.ShouldReleaseImmediately)
        {
            _jobEnqueuer.EnqueueReleaseSingleJob(job.JobId, etDate, slot.Value);
            _logger.LogInformation(
                "[JobWorker] Queued JobId {JobId} (QueueId {QueueId}) and enqueued immediate Release Gate dispatch.",
                job.JobId,
                upsertResult.Item.QueueId);
        }
        else
        {
            _logger.LogInformation(
                "[JobWorker] Queued rendered MIME digest for JobId {JobId} (QueueId {QueueId}, Services={Services}, Degraded={Degraded}, ReleaseAt={ReleaseAt:O}).",
                job.JobId,
                upsertResult.Item.QueueId,
                serviceBlocks.Count,
                degradedCount > 0,
                releaseAtUtc);
        }

        return new JobWorkerExecutionResult(
            JobId: job.JobId,
            EtDate: etDate,
            TimeSlot: slot,
            CorrelationId: correlationId,
            Outcome: JobWorkerOutcomeKind.Queued,
            RenderedServiceCount: serviceBlocks.Count,
            DegradedServiceCount: degradedCount,
            Message: upsertResult.ShouldReleaseImmediately
                ? "Queued and dispatched for immediate release."
                : "Queued for scheduled Release Gate.");
    }

    private async Task<CombinationBlockOutcome> ResolveCombinationBlockAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot slot,
        Guid correlationId,
        string promptHash,
        string workerId,
        CancellationToken cancellationToken)
    {
        for (var acquireAttempt = 0; acquireAttempt < 3; acquireAttempt++)
        {
            var gate = await _distributedCache.TryAcquireCombinationGateAsync(
                selection,
                etDate,
                slot,
                promptHash,
                workerId,
                CombinationLeaseDuration,
                maxAttempts: 3,
                cancellationToken: cancellationToken);

            switch (gate.Kind)
            {
                case CacheLeaseOutcomeKind.Hit when gate.Value is not null:
                    return CombinationBlockOutcome.FromHit(BuildBlockFromReport(selection, gate.Value, gate.IsDegraded, explicitDegradedSources: null));

                case CacheLeaseOutcomeKind.FailedCooldown:
                    return CombinationBlockOutcome.FromUnavailable(
                        BuildUnavailableBlock(selection, gate.ErrorMessage ?? "Service data temporarily unavailable."));

                case CacheLeaseOutcomeKind.Acquired:
                    return await ResolveOwnedCombinationAsync(
                        selection,
                        etDate,
                        slot,
                        correlationId,
                        promptHash,
                        workerId,
                        cancellationToken);

                case CacheLeaseOutcomeKind.PendingByOther:
                    var polled = await PollCombinationCacheAsync(selection, etDate, slot, promptHash, cancellationToken);
                    if (polled.ShouldReacquire)
                    {
                        continue;
                    }

                    return polled.Outcome;

                default:
                    continue;
            }
        }

        return CombinationBlockOutcome.FromUnavailable(
            BuildUnavailableBlock(selection, "Unable to acquire combination cache gate after retries."));
    }

    private async Task<CombinationBlockOutcome> ResolveOwnedCombinationAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot slot,
        Guid correlationId,
        string promptHash,
        string workerId,
        CancellationToken cancellationToken)
    {
        try
        {
            var resolved = await _dataServiceResolver.ResolveSelectionAsync(
                selection,
                etDate,
                slot,
                correlationId,
                promptHash,
                workerId,
                cancellationToken);

            switch (resolved.Outcome)
            {
                case DataServiceResolveOutcomeKind.AwaitingWebhooks:
                    // Release PENDING combination lease cleanly so no stale lock remains while waiting on webhooks.
                    await _distributedCache.ReleaseCombinationLeaseAsync(
                        selection,
                        etDate,
                        slot,
                        promptHash,
                        workerId,
                        cancellationToken);
                    return CombinationBlockOutcome.AwaitingWebhooks(resolved.PendingWebhookRunIds ?? []);

                case DataServiceResolveOutcomeKind.AllSourcesFailed:
                    var reason = resolved.ErrorMessage ?? "All selected data sources failed.";
                    await _distributedCache.MarkCombinationFailedAsync(
                        selection,
                        etDate,
                        slot,
                        promptHash,
                        reason,
                        CombinationFailureCooldown,
                        ownerWorkerId: workerId,
                        cancellationToken: cancellationToken);
                    return CombinationBlockOutcome.FromUnavailable(BuildUnavailableBlock(selection, reason));

                case DataServiceResolveOutcomeKind.Resolved when resolved.Report is not null:
                    var ttl = resolved.RecommendedTtl ?? TimeSpan.FromMinutes(resolved.IsDegraded ? 10 : 60);
                    await _distributedCache.MarkCombinationReadyAsync(
                        resolved.Report,
                        ttl,
                        resolved.IsDegraded,
                        workerId,
                        cancellationToken);

                    return CombinationBlockOutcome.FromEnriched(
                        BuildBlockFromReport(selection, resolved.Report, resolved.IsDegraded, resolved.DegradedSources));

                default:
                    await _distributedCache.MarkCombinationFailedAsync(
                        selection,
                        etDate,
                        slot,
                        promptHash,
                        "Resolver returned an empty report.",
                        CombinationFailureCooldown,
                        ownerWorkerId: workerId,
                        cancellationToken: cancellationToken);
                    return CombinationBlockOutcome.FromUnavailable(
                        BuildUnavailableBlock(selection, "Service summary could not be generated."));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await _distributedCache.ReleaseCombinationLeaseAsync(
                selection,
                etDate,
                slot,
                promptHash,
                workerId,
                CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "[JobWorker] Combination resolution failed for {Service} [{Sources}] @ {EtDate} {Slot} ET.",
                selection.Service.Value,
                selection.CanonicalSourcesKey,
                etDate,
                slot.Value);

            await _distributedCache.MarkCombinationFailedAsync(
                selection,
                etDate,
                slot,
                promptHash,
                ex.Message,
                CombinationFailureCooldown,
                ownerWorkerId: workerId,
                cancellationToken: CancellationToken.None);

            return CombinationBlockOutcome.FromUnavailable(
                BuildUnavailableBlock(selection, "Service summary temporarily unavailable due to an upstream error."));
        }
    }

    private async Task<(CombinationBlockOutcome Outcome, bool ShouldReacquire)> PollCombinationCacheAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot slot,
        string promptHash,
        CancellationToken cancellationToken)
    {
        var deadlineUtc = _timeProvider.GetUtcNow().Add(CombinationPollBudget);
        var pollIndex = 0;

        while (_timeProvider.GetUtcNow() < deadlineUtc)
        {
            var baseMs = PollBackoffMilliseconds[Math.Min(pollIndex, PollBackoffMilliseconds.Length - 1)];
            var jitterMs = Random.Shared.Next(0, Math.Max(25, baseMs / 4));
            pollIndex++;

            await Task.Delay(TimeSpan.FromMilliseconds(baseMs + jitterMs), _timeProvider, cancellationToken);

            var state = await _distributedCache.GetCombinationGateStateAsync(
                selection,
                etDate,
                slot,
                promptHash,
                cancellationToken);

            switch (state.Kind)
            {
                case CacheLeaseOutcomeKind.Hit when state.Value is not null:
                    return (
                        CombinationBlockOutcome.FromHit(
                            BuildBlockFromReport(selection, state.Value, state.IsDegraded, explicitDegradedSources: null)),
                        false);

                case CacheLeaseOutcomeKind.FailedCooldown:
                    return (
                        CombinationBlockOutcome.FromUnavailable(
                            BuildUnavailableBlock(selection, state.ErrorMessage ?? "Service temporarily unavailable.")),
                        false);

                case CacheLeaseOutcomeKind.Missing:
                    return (CombinationBlockOutcome.Empty, true);

                case CacheLeaseOutcomeKind.PendingByOther
                    when state.LockedUntilUtc.HasValue && state.LockedUntilUtc.Value <= _timeProvider.GetUtcNow():
                    return (CombinationBlockOutcome.Empty, true);
            }
        }

        return (
            CombinationBlockOutcome.FromUnavailable(
                BuildUnavailableBlock(selection, "Timed out waiting for concurrent digest synthesis.")),
            false);
    }

    private static List<ServiceSourceSelection> BuildOrderedSelections(UserJob job)
    {
        var selections = new List<ServiceSourceSelection>();
        foreach (var selectedService in job.SelectedServices
                     .OrderBy(s => s.DisplayOrder)
                     .ThenBy(s => s.Service, StringComparer.OrdinalIgnoreCase))
        {
            var serviceResult = ServiceName.Create(selectedService.Service);
            if (serviceResult.IsFailure)
            {
                continue;
            }

            var sources = selectedService.SelectedSources
                .Select(s => s.DataSource)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();

            if (sources.Count == 0)
            {
                continue;
            }

            selections.Add(ServiceSourceSelection.Create(serviceResult.Value, sources));
        }

        return selections;
    }

    private static ServiceDigestBlock BuildBlockFromReport(
        ServiceSourceSelection selection,
        ServiceCombinationReport report,
        bool isDegraded,
        IReadOnlyList<string>? explicitDegradedSources)
    {
        IReadOnlyList<string>? degradedSources = null;
        if (explicitDegradedSources is { Count: > 0 })
        {
            degradedSources = explicitDegradedSources;
        }
        else if (isDegraded)
        {
            var present = report.RawPayloads
                .Select(p => p.DataSourceId)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var missing = selection.CanonicalDataSources
                .Where(s => !present.Contains(s))
                .ToList();

            degradedSources = missing.Count > 0 ? missing : ["Partial source data"];
        }

        return new ServiceDigestBlock(
            Service: selection.Service,
            SelectedDataSources: selection.CanonicalDataSources,
            Analysis: report.Analysis,
            SourcePayloads: report.RawPayloads,
            DegradedSources: degradedSources,
            IsUnavailable: false,
            UnavailableReason: null);
    }

    private static ServiceDigestBlock BuildUnavailableBlock(ServiceSourceSelection selection, string reason) =>
        new(
            Service: selection.Service,
            SelectedDataSources: selection.CanonicalDataSources,
            Analysis: new ModularLlmReport(
                Headline: $"{selection.Service.Value} Temporarily Unavailable",
                Summary: reason,
                KeyTakeaways: [],
                WatchItems: [],
                OverallSignal: null,
                SentimentScore: null,
                ModelUsed: "unavailable"),
            SourcePayloads: [],
            DegradedSources: selection.CanonicalDataSources,
            IsUnavailable: true,
            UnavailableReason: reason);

    private static DigestExecutiveSummary BuildExecutiveSummary(
        IReadOnlyList<ServiceDigestBlock> blocks,
        TriggerTimeSlot slot,
        int cacheHits,
        int enrichedCount)
    {
        var bullish = blocks.Count(b => !b.IsUnavailable && string.Equals(b.Analysis.OverallSignal, "BULLISH", StringComparison.OrdinalIgnoreCase));
        var bearish = blocks.Count(b => !b.IsUnavailable && string.Equals(b.Analysis.OverallSignal, "BEARISH", StringComparison.OrdinalIgnoreCase));
        var neutral = blocks.Count(b => !b.IsUnavailable && string.Equals(b.Analysis.OverallSignal, "NEUTRAL", StringComparison.OrdinalIgnoreCase));

        var headline = $"Market & Intelligence Digest ({blocks.Count} Service{(blocks.Count == 1 ? string.Empty : "s")}) - {slot.Value} ET";

        return new DigestExecutiveSummary(
            TotalServices: blocks.Count,
            FirstPathCacheHits: cacheHits,
            SecondPathEnriched: enrichedCount,
            BullishCount: bullish,
            BearishCount: bearish,
            NeutralCount: neutral,
            Headline: headline);
    }

    private static DateTimeOffset ComputeSlotReleaseUtc(DateOnly etDate, TriggerTimeSlot timeSlot)
    {
        var localDateTime = etDate.ToDateTime(timeSlot.Time, DateTimeKind.Unspecified);
        var easternZone = EasternTimeHelper.EasternTimeZone;
        if (easternZone.IsInvalidTime(localDateTime))
        {
            localDateTime = localDateTime.AddHours(1);
        }

        var offset = easternZone.GetUtcOffset(localDateTime);
        return new DateTimeOffset(localDateTime, offset).ToUniversalTime();
    }

    private sealed record CombinationBlockOutcome(
        ServiceDigestBlock? Block = null,
        bool WasCacheHit = false,
        IReadOnlyList<string>? PendingWebhookRunIds = null)
    {
        public static CombinationBlockOutcome Empty { get; } = new();

        public static CombinationBlockOutcome FromHit(ServiceDigestBlock block) =>
            new(Block: block, WasCacheHit: true);

        public static CombinationBlockOutcome FromEnriched(ServiceDigestBlock block) =>
            new(Block: block, WasCacheHit: false);

        public static CombinationBlockOutcome FromUnavailable(ServiceDigestBlock block) =>
            new(Block: block, WasCacheHit: false);

        public static CombinationBlockOutcome AwaitingWebhooks(IReadOnlyList<string> runIds) =>
            new(PendingWebhookRunIds: runIds);
    }
}
