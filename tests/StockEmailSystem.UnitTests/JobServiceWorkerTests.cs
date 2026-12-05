using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using MimeKit;
using NSubstitute;
using StockEmailSystem.DataBuilder.Workers;
using StockEmailSystem.DataService.Abstractions;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Email;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;
using StockEmailSystem.EmailFactory.Rendering;

namespace StockEmailSystem.UnitTests;

public sealed class JobServiceWorkerTests
{
    private static readonly DateOnly EtDate = new(2026, 12, 3);
    private static readonly TriggerTimeSlot Slot = TriggerTimeSlot.Create("08:00").Value;
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 3, 12, 45, 0, TimeSpan.Zero);

    [Fact]
    public async Task ExecuteUserJobAsync_WhenCombinationAwaitingWebhooks_ReleasesCombinationLeaseAttachesWaiterAndYields()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var userUuid = Guid.NewGuid();
        var correlationId = Guid.NewGuid();
        var job = BuildJob(jobId, userUuid, ("NVDA_TICKER", 0, [DataSourceIds.ApifySentiment]));

        var jobRepo = Substitute.For<IUserJobRepository>();
        jobRepo.GetByJobIdAsync(jobId, Arg.Any<CancellationToken>()).Returns(job);

        var cache = Substitute.For<IDistributedDataCache>();
        cache.TryAcquireCombinationGateAsync(Arg.Any<ServiceSourceSelection>(), EtDate, Slot, "hash1", Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CacheLeaseOutcome<ServiceCombinationReport>(CacheLeaseOutcomeKind.Acquired, OwnerWorkerId: "w1"));

        var resolver = Substitute.For<IDataServiceResolver>();
        resolver.ResolveSelectionAsync(Arg.Any<ServiceSourceSelection>(), EtDate, Slot, correlationId, "hash1", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(DataServiceResolveResult.AwaitingWebhooks(["run-abc"]));

        var webhookStore = Substitute.For<IWebhookRunStore>();
        webhookStore.GetByRunIdAsync("run-abc", Arg.Any<CancellationToken>())
            .Returns(new InFlightWebhookRun { RunId = "run-abc", Status = WebhookRunStatus.AwaitingWebhook });

        var mimeBuilder = Substitute.For<IMimeDigestBuilder>();
        var queueRepo = Substitute.For<IEmailQueueRepository>();
        var promptProvider = Substitute.For<IPromptVersionProvider>();
        promptProvider.ComputeCombinationPromptHash(Arg.Any<IReadOnlyList<string>>()).Returns("hash1");
        var enqueuer = Substitute.For<IJobEnqueuer>();

        var worker = new JobServiceWorker(
            jobRepo, cache, resolver, webhookStore, mimeBuilder, queueRepo, promptProvider, enqueuer,
            new FixedTimeProvider(NowUtc), NullLogger<JobServiceWorker>.Instance);

        // Act
        var result = await worker.ExecuteUserJobAsync(jobId, EtDate, "08:00", correlationId, releaseImmediately: false);

        // Assert
        result.Outcome.Should().Be(JobWorkerOutcomeKind.AwaitingWebhooks);

        await cache.Received(1).ReleaseCombinationLeaseAsync(
            Arg.Any<ServiceSourceSelection>(), EtDate, Slot, "hash1", Arg.Any<string>(), Arg.Any<CancellationToken>());
        await webhookStore.Received(1).AttachWaiterAsync(
            Arg.Is<WebhookJobWaiter>(w => w.RunId == "run-abc" && w.JobId == jobId && w.CorrelationId == correlationId),
            Arg.Any<CancellationToken>());
        await queueRepo.DidNotReceive().UpsertQueuedAsync(Arg.Any<EmailQueueItem>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteUserJobAsync_WhenAllServicesFail_FailsWithoutQueuingEmptyEmail()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var userUuid = Guid.NewGuid();
        var job = BuildJob(jobId, userUuid, ("NVDA_TICKER", 0, [DataSourceIds.Databento]));

        var jobRepo = Substitute.For<IUserJobRepository>();
        jobRepo.GetByJobIdAsync(jobId, Arg.Any<CancellationToken>()).Returns(job);

        var cache = Substitute.For<IDistributedDataCache>();
        cache.TryAcquireCombinationGateAsync(Arg.Any<ServiceSourceSelection>(), EtDate, Slot, "hash1", Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CacheLeaseOutcome<ServiceCombinationReport>(CacheLeaseOutcomeKind.Acquired, OwnerWorkerId: "w1"));

        var resolver = Substitute.For<IDataServiceResolver>();
        resolver.ResolveSelectionAsync(Arg.Any<ServiceSourceSelection>(), EtDate, Slot, Arg.Any<Guid>(), "hash1", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(DataServiceResolveResult.AllSourcesFailed([DataSourceIds.Databento]));

        var webhookStore = Substitute.For<IWebhookRunStore>();
        var mimeBuilder = Substitute.For<IMimeDigestBuilder>();
        var queueRepo = Substitute.For<IEmailQueueRepository>();
        var promptProvider = Substitute.For<IPromptVersionProvider>();
        promptProvider.ComputeCombinationPromptHash(Arg.Any<IReadOnlyList<string>>()).Returns("hash1");
        var enqueuer = Substitute.For<IJobEnqueuer>();

        var worker = new JobServiceWorker(
            jobRepo, cache, resolver, webhookStore, mimeBuilder, queueRepo, promptProvider, enqueuer,
            new FixedTimeProvider(NowUtc), NullLogger<JobServiceWorker>.Instance);

        // Act
        var result = await worker.ExecuteUserJobAsync(jobId, EtDate, "08:00", Guid.NewGuid());

        // Assert
        result.Outcome.Should().Be(JobWorkerOutcomeKind.Failed);
        await cache.Received(1).MarkCombinationFailedAsync(
            Arg.Any<ServiceSourceSelection>(), EtDate, Slot, "hash1", Arg.Any<string>(),
            TimeSpan.FromSeconds(30), Arg.Any<TimeSpan?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        await queueRepo.DidNotReceive().UpsertQueuedAsync(Arg.Any<EmailQueueItem>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteUserJobAsync_WhenLateArrivalRequiresImmediateRelease_QueuesMimeAndEnqueuesReleaseSingleJob()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var userUuid = Guid.NewGuid();
        var job = BuildJob(
            jobId,
            userUuid,
            ("NVDA_TICKER", 0, [DataSourceIds.Databento]),
            ("MSFT_TICKER", 1, [DataSourceIds.Databento]));

        var jobRepo = Substitute.For<IUserJobRepository>();
        jobRepo.GetByJobIdAsync(jobId, Arg.Any<CancellationToken>()).Returns(job);

        var nvdaReport = new ServiceCombinationReport(
            ServiceName.Create("NVDA_TICKER").Value,
            [DataSourceIds.Databento],
            EtDate,
            Slot,
            "hash1",
            new ModularLlmReport("NVDA Up", "Strong session", ["Up 2%"], [], "BULLISH", 75, "deepseek-chat"),
            [],
            NowUtc);

        var cache = Substitute.For<IDistributedDataCache>();
        cache.TryAcquireCombinationGateAsync(
                Arg.Is<ServiceSourceSelection>(s => s.Service.Value == "NVDA_TICKER"),
                EtDate, Slot, "hash1", Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CacheLeaseOutcome<ServiceCombinationReport>(CacheLeaseOutcomeKind.Hit, nvdaReport));

        cache.TryAcquireCombinationGateAsync(
                Arg.Is<ServiceSourceSelection>(s => s.Service.Value == "MSFT_TICKER"),
                EtDate, Slot, "hash1", Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CacheLeaseOutcome<ServiceCombinationReport>(CacheLeaseOutcomeKind.FailedCooldown, ErrorMessage: "MSFT failed"));

        var resolver = Substitute.For<IDataServiceResolver>();
        var webhookStore = Substitute.For<IWebhookRunStore>();

        var mimeBuilder = Substitute.For<IMimeDigestBuilder>();
        mimeBuilder.RenderToRawMimeAsync(Arg.Any<DigestEmailPayload>(), Arg.Any<CancellationToken>())
            .Returns(new RenderedMimeDigest("Digest Subject", "From: a@b.com\r\n\r\nHello", new MimeMessage()));

        var queueRepo = Substitute.For<IEmailQueueRepository>();
        queueRepo.UpsertQueuedAsync(Arg.Any<EmailQueueItem>(), false, Arg.Any<CancellationToken>())
            .Returns(ci => new EmailQueueUpsertResult(ci.Arg<EmailQueueItem>(), ShouldReleaseImmediately: true));

        var promptProvider = Substitute.For<IPromptVersionProvider>();
        promptProvider.ComputeCombinationPromptHash(Arg.Any<IReadOnlyList<string>>()).Returns("hash1");
        var enqueuer = Substitute.For<IJobEnqueuer>();

        var worker = new JobServiceWorker(
            jobRepo, cache, resolver, webhookStore, mimeBuilder, queueRepo, promptProvider, enqueuer,
            new FixedTimeProvider(NowUtc), NullLogger<JobServiceWorker>.Instance);

        // Act
        var result = await worker.ExecuteUserJobAsync(jobId, EtDate, "08:00", Guid.NewGuid(), releaseImmediately: false);

        // Assert
        result.Outcome.Should().Be(JobWorkerOutcomeKind.Queued);
        result.RenderedServiceCount.Should().Be(2);
        result.DegradedServiceCount.Should().Be(1);

        await queueRepo.Received(1).UpsertQueuedAsync(
            Arg.Is<EmailQueueItem>(q => q.JobId == jobId && q.IsDegraded && q.ServiceCount == 2),
            false,
            Arg.Any<CancellationToken>());
        enqueuer.Received(1).EnqueueReleaseSingleJob(jobId, EtDate, "08:00");
    }

    private static UserJob BuildJob(
        Guid jobId,
        Guid userUuid,
        params (string Service, int Order, string[] Sources)[] services)
    {
        var job = new UserJob
        {
            JobId = jobId,
            Uuid = userUuid,
            TriggerTimeStamp = "08:00",
            IsEnabled = true,
            User = new User { Uuid = userUuid, UserName = "Tyler", Email = "tyler@example.com" }
        };

        foreach (var (svc, order, sources) in services)
        {
            var selected = new UserSelectedService
            {
                Uuid = userUuid,
                JobId = jobId,
                Service = svc,
                DisplayOrder = order
            };

            foreach (var src in sources)
            {
                selected.SelectedSources.Add(new UserSelectedSource
                {
                    Uuid = userUuid,
                    JobId = jobId,
                    Service = svc,
                    DataSource = src
                });
            }

            job.SelectedServices.Add(selected);
        }

        return job;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
