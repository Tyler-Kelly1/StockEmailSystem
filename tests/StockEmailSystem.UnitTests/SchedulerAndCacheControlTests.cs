using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StockEmailSystem.DataService.Abstractions;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Scheduler.Configuration;
using StockEmailSystem.Scheduler.HangfireJobs;
using StockEmailSystem.Scheduler.Services;

namespace StockEmailSystem.UnitTests;

public sealed class SchedulerAndCacheControlTests
{
    [Fact]
    public async Task StartSlotJobsJob_ExecuteUpcomingEasternSlotAsync_ResolvesTPlus15AndFansOutPerJob()
    {
        // 07:45 EST (UTC-5 in December) = 12:45 UTC -> prepares 08:00 ET slot
        var nowUtc = new DateTimeOffset(2026, 12, 3, 12, 45, 0, TimeSpan.Zero);
        var slot0800 = TriggerTimeSlot.Create("08:00").Value;
        var job1 = new UserJob { JobId = Guid.NewGuid(), Uuid = Guid.NewGuid(), TriggerTimeStamp = "08:00", IsEnabled = true };
        var job2 = new UserJob { JobId = Guid.NewGuid(), Uuid = Guid.NewGuid(), TriggerTimeStamp = "08:00", IsEnabled = true };

        var jobRepo = Substitute.For<IUserJobRepository>();
        jobRepo.GetEnabledJobsForSlotAsync(slot0800, Arg.Any<CancellationToken>())
            .Returns([job1, job2]);

        var enqueuer = Substitute.For<IJobEnqueuer>();
        enqueuer.EnqueueUserJob(Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<bool>())
            .Returns("hf-1");

        var startJob = new StartSlotJobsJob(
            jobRepo,
            enqueuer,
            Options.Create(new SchedulerOptions { PrepareLeadMinutes = 15 }),
            new FixedTimeProvider(nowUtc),
            NullLogger<StartSlotJobsJob>.Instance);

        // Act
        var count = await startJob.ExecuteUpcomingEasternSlotAsync();

        // Assert
        count.Should().Be(2);
        enqueuer.Received(1).EnqueueUserJob(job1.JobId, new DateOnly(2026, 12, 3), "08:00", Arg.Any<Guid>(), false);
        enqueuer.Received(1).EnqueueUserJob(job2.JobId, new DateOnly(2026, 12, 3), "08:00", Arg.Any<Guid>(), false);
    }

    [Fact]
    public void StartSlotJobsJob_ResolveUpcomingEasternSlot_HandlesMidnightRolloverAndJitter()
    {
        // 23:44:55 EST on Dec 3 = 04:44:55 UTC on Dec 4 -> +15m = 23:59:55 EST -> snaps to 00:00 on Dec 4 ET
        var nearMidnightUtc = new DateTimeOffset(2026, 12, 4, 4, 44, 55, TimeSpan.Zero);
        var (etDate, slot) = StartSlotJobsJob.ResolveUpcomingEasternSlot(nearMidnightUtc, prepareLeadMinutes: 15);

        etDate.Should().Be(new DateOnly(2026, 12, 4));
        slot.Value.Should().Be("00:00");
    }

    [Fact]
    public async Task CacheControlService_RunCleanupCycleAsync_LoopsBatchesAndSummarizesAllCounters()
    {
        // Arrange
        var nowUtc = new DateTimeOffset(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);
        var cache = Substitute.For<IDistributedDataCache>();
        cache.DeleteExpiredRawBatchAsync(50, Arg.Any<CancellationToken>()).Returns(50, 12);
        cache.DeleteExpiredCombinationBatchAsync(50, Arg.Any<CancellationToken>()).Returns(8);
        cache.ReclaimStalePendingLeasesAsync(Arg.Any<CancellationToken>()).Returns(new StaleLeaseReclaimResult(2, 1));

        var queueRepo = Substitute.For<IEmailQueueRepository>();
        queueRepo.StripExpiredSentMimeBodiesAsync(nowUtc.AddDays(-14), 50, Arg.Any<CancellationToken>()).Returns(15);
        queueRepo.MarkExpiredGraceWindowsAsMissedAsync(nowUtc, Arg.Any<CancellationToken>()).Returns(3);

        var service = new CacheControlService(
            cache,
            queueRepo,
            Options.Create(new SchedulerOptions { CacheCleanupBatchSize = 50, SentMimeRetentionDays = 14 }),
            new FixedTimeProvider(nowUtc),
            NullLogger<CacheControlService>.Instance);

        // Act
        var summary = await service.RunCleanupCycleAsync();

        // Assert
        summary.RawRowsDeleted.Should().Be(62);
        summary.CombinationRowsDeleted.Should().Be(8);
        summary.RawPendingReclaimed.Should().Be(2);
        summary.CombinationPendingReclaimed.Should().Be(1);
        summary.SentMimeBodiesStripped.Should().Be(15);
        summary.MissedWindowsMarked.Should().Be(3);
    }

    [Fact]
    public async Task WebhookTimeoutReaperJob_RescuesSucceededRunAndTimesOutStuckRun()
    {
        // Arrange
        var nowUtc = new DateTimeOffset(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);
        var etDate = new DateOnly(2026, 12, 3);

        var rescuedRun = new InFlightWebhookRun
        {
            RunId = "run-rescued",
            DataSourceId = DataSourceIds.ApifySentiment,
            EtDate = etDate,
            TimeSlot = "08:00",
            DefaultDatasetId = "ds-rescued",
            ServicesJson = "[\"NVDA_TICKER\"]",
            Status = WebhookRunStatus.AwaitingWebhook,
            TimeoutAtUtc = nowUtc.AddMinutes(-1)
        };

        var stuckRun = new InFlightWebhookRun
        {
            RunId = "run-stuck",
            DataSourceId = DataSourceIds.ApifySentiment,
            EtDate = etDate,
            TimeSlot = "08:00",
            ServicesJson = "[\"MSFT_TICKER\"]",
            Status = WebhookRunStatus.AwaitingWebhook,
            TimeoutAtUtc = nowUtc.AddMinutes(-2)
        };

        var webhookStore = Substitute.For<IWebhookRunStore>();
        webhookStore.GetOverdueRunsAsync(nowUtc, Arg.Any<CancellationToken>()).Returns([rescuedRun, stuckRun]);
        webhookStore.MarkRunTimedOutAsync("run-stuck", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        var waitingJobId = Guid.NewGuid();
        var waitingCorrId = Guid.NewGuid();
        webhookStore.GetReadyJobsToResumeForRunAsync("run-stuck", Arg.Any<CancellationToken>())
            .Returns([new ReadyWebhookJobResume(waitingJobId, etDate, "08:00", waitingCorrId, false)]);

        var cache = Substitute.For<IDistributedDataCache>();
        var apifyClient = Substitute.For<IApifyClient>();
        apifyClient.GetRunStatusAsync("run-rescued", Arg.Any<CancellationToken>())
            .Returns(new ApifyRunStatus("run-rescued", "SUCCEEDED", "ds-rescued"));
        apifyClient.GetRunStatusAsync("run-stuck", Arg.Any<CancellationToken>())
            .Returns(new ApifyRunStatus("run-stuck", "RUNNING", "ds-stuck"));

        var webhookHandler = Substitute.For<IApifyWebhookHandler>();
        var enqueuer = Substitute.For<IJobEnqueuer>();

        var reaper = new WebhookTimeoutReaperJob(
            webhookStore, cache, apifyClient, webhookHandler, enqueuer,
            new FixedTimeProvider(nowUtc), NullLogger<WebhookTimeoutReaperJob>.Instance);

        // Act
        var processed = await reaper.ExecuteAsync();

        // Assert
        processed.Should().Be(2);
        await webhookHandler.Received(1).HandleWebhookAsync(
            Arg.Is<ApifyWebhookPayload>(p => p.RunId == "run-rescued" && p.Status == "SUCCEEDED"),
            null,
            Arg.Any<CancellationToken>());
        await cache.Received(1).MarkRawFailedAsync(
            DataSourceIds.ApifySentiment, ServiceName.Create("MSFT_TICKER").Value, etDate, TriggerTimeSlot.Create("08:00").Value,
            Arg.Any<string>(), TimeSpan.FromSeconds(30), Arg.Any<TimeSpan?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        enqueuer.Received(1).EnqueueUserJob(waitingJobId, etDate, "08:00", waitingCorrId, false);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
