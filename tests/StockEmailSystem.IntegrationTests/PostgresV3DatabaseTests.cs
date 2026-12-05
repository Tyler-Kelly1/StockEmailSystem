using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;
using StockEmailSystem.Infrastructure.Caching;
using StockEmailSystem.Infrastructure.Identity;
using StockEmailSystem.Infrastructure.Persistence;
using StockEmailSystem.Infrastructure.Persistence.Repositories;
using StockEmailSystem.IntegrationTests.Fixtures;

namespace StockEmailSystem.IntegrationTests;

[Collection(PostgresIntegrationCollection.Name)]
public sealed class PostgresV3DatabaseTests
{
    private readonly PostgresContainerFixture _fixture;

    public PostgresV3DatabaseTests(PostgresContainerFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task InitialV3Schema_AppliesCleanly_SeedsCatalogsSetsUnloggedCachesAndSeedsDevAccountIdempotently()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var publicCatalogRepo = new PublicCatalogRepository(dbContext);
        var serviceRepo = new ServiceCatalogRepository(dbContext);
        var dataSourceRepo = new DataSourceRepository(dbContext);

        // Act: Verify UNLOGGED persistence on cache tables
        var rawPersistence = await GetTablePersistenceAsync("raw_data_cache");
        var comboPersistence = await GetTablePersistenceAsync("data_combination_cache");
        var queuePersistence = await GetTablePersistenceAsync("email_queue");

        var services = await serviceRepo.GetAllWithAllowedSourcesAsync();
        var dataSources = await dataSourceRepo.GetAllAsync();
        var publicServices = await publicCatalogRepo.GetPublicServicesAsync();
        var publicDataSources = await publicCatalogRepo.GetPublicDataSourcesAsync();
        var compatibility = await publicCatalogRepo.GetCompatibilityMapAsync();

        // Assert: UNLOGGED cache tables, LOGGED email_queue
        rawPersistence.Should().Be('u');
        comboPersistence.Should().Be('u');
        queuePersistence.Should().Be('p');

        // Assert: Catalog seeds
        services.Select(s => s.Service).Should().BeEquivalentTo(["NVDA_TICKER", "MSFT_TICKER", "TEST_MOCK"]);
        services.Single(s => s.Service == "NVDA_TICKER").AcceptsDataSource(DataSourceIds.Databento).Should().BeTrue();
        services.Single(s => s.Service == "NVDA_TICKER").AcceptsDataSource(DataSourceIds.ApifySentiment).Should().BeTrue();
        services.Single(s => s.Service == "TEST_MOCK").AcceptsDataSource(DataSourceIds.Databento).Should().BeFalse();
        services.Single(s => s.Service == "TEST_MOCK").AcceptsDataSource(DataSourceIds.ArbitraryDataClient).Should().BeTrue();

        dataSources.Select(d => d.DataSource).Should().BeEquivalentTo(DataSourceIds.All);
        dataSources.Should().OnlyContain(d => d.CostPerRequest == null);

        publicServices.Select(p => p.Service).Should().ContainInOrder("NVDA_TICKER", "MSFT_TICKER", "TEST_MOCK");
        publicDataSources.Select(p => p.DataSource).Should().ContainInOrder(
            DataSourceIds.Databento,
            DataSourceIds.ApifySentiment,
            DataSourceIds.ArbitraryDataClient);
        compatibility["TEST_MOCK"].Should().BeEquivalentTo([DataSourceIds.ArbitraryDataClient]);
        compatibility["NVDA_TICKER"].Should().BeEquivalentTo(DataSourceIds.All);

        // Act & Assert: DevelopmentDataSeeder is idempotent and links AspNetUsers 1:1 with users
        var sc = new ServiceCollection();
        sc.AddLogging();
        sc.AddSingleton<TimeProvider>(new MutableTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero)));
        sc.AddDbContext<StockEmailDbContext>(o => o.UseNpgsql(_fixture.DataSource));
        sc.AddIdentityCore<ApplicationUser>()
            .AddEntityFrameworkStores<StockEmailDbContext>();
        sc.AddScoped<DevelopmentDataSeeder>();

        await using var provider = sc.BuildServiceProvider();
        using (var scope1 = provider.CreateScope())
        {
            await scope1.ServiceProvider.GetRequiredService<DevelopmentDataSeeder>().SeedAsync();
        }

        using (var scope2 = provider.CreateScope())
        {
            await scope2.ServiceProvider.GetRequiredService<DevelopmentDataSeeder>().SeedAsync();
            var userManager = scope2.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var seededIdentity = await userManager.FindByIdAsync(DevelopmentSeedIds.TylerUserUuid.ToString());
            seededIdentity.Should().NotBeNull();
            (await userManager.CheckPasswordAsync(seededIdentity!, DevelopmentSeedIds.DefaultDevPassword)).Should().BeTrue();

            var jobRepo = new UserJobRepository(
                scope2.ServiceProvider.GetRequiredService<StockEmailDbContext>(),
                scope2.ServiceProvider.GetRequiredService<TimeProvider>());
            var job = await jobRepo.GetByUserAndJobIdAsync(DevelopmentSeedIds.TylerUserUuid, DevelopmentSeedIds.TylerMorningJobId);
            job.Should().NotBeNull();
            job!.TriggerTimeStamp.Should().Be("08:00");
            job.IsEnabled.Should().BeTrue();
            job.SelectedServices.Select(s => s.Service).Should().ContainInOrder("NVDA_TICKER", "MSFT_TICKER", "TEST_MOCK");
        }
    }

    [Fact]
    public async Task TryAcquireCombinationGateAsync_WhenTenWorkersRaceConcurrently_ExactlyOneAcquiresAndAllReadHitAfterMarkReady()
    {
        // Arrange
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 45, 0, TimeSpan.Zero));
        var cache = new PostgresDataSourceCache(_fixture.DataSource, clock, NullLogger<PostgresDataSourceCache>.Instance);

        var service = ServiceName.Create("NVDA_TICKER").Value;
        var selection = ServiceSourceSelection.Create(service, [DataSourceIds.ApifySentiment, DataSourceIds.Databento]);
        var etDate = new DateOnly(2026, 12, 3);
        var slot = TriggerTimeSlot.Create("08:00").Value;
        var promptHash = $"race-{Guid.NewGuid():N}"[..16];

        // Act: 10 parallel workers race to acquire the PG LOCK GATE
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(1, 10)
            .Select(async workerNum =>
            {
                await startGate.Task;
                return await cache.TryAcquireCombinationGateAsync(
                    selection,
                    etDate,
                    slot,
                    promptHash,
                    ownerWorkerId: $"worker-{workerNum}",
                    leaseDuration: TimeSpan.FromSeconds(45));
            })
            .ToArray();

        startGate.SetResult();
        var outcomes = await Task.WhenAll(tasks);

        // Assert: Strictly 1 winner, 9 waiters
        var winners = outcomes.Where(o => o.Kind == CacheLeaseOutcomeKind.Acquired).ToList();
        var waiters = outcomes.Where(o => o.Kind == CacheLeaseOutcomeKind.PendingByOther).ToList();
        winners.Should().ContainSingle();
        waiters.Should().HaveCount(9);

        var winnerId = winners[0].OwnerWorkerId!;
        var sampleReport = BuildSampleCombinationReport(service, selection.CanonicalDataSources, etDate, slot, promptHash, clock.GetUtcNow());

        // Act: Winner marks combination READY
        await cache.MarkCombinationReadyAsync(sampleReport, TimeSpan.FromHours(20), isDegraded: false, ownerWorkerId: winnerId);

        // Assert: All 10 workers now read Cache Hit with intact decimal & value object payload
        var postReadyOutcomes = await Task.WhenAll(
            Enumerable.Range(1, 10).Select(workerNum =>
                cache.TryAcquireCombinationGateAsync(
                    selection,
                    etDate,
                    slot,
                    promptHash,
                    ownerWorkerId: $"worker-reader-{workerNum}",
                    leaseDuration: TimeSpan.FromSeconds(45))));

        postReadyOutcomes.Should().OnlyContain(o => o.Kind == CacheLeaseOutcomeKind.Hit);
        postReadyOutcomes[0].Value.Should().NotBeNull();
        postReadyOutcomes[0].Value!.Service.Should().Be(service);
        postReadyOutcomes[0].Value!.TimeSlot.Should().Be(slot);
        postReadyOutcomes[0].Value!.RawPayloads[0].PriceSnapshot!.Close.Should().Be(145.67m);
        postReadyOutcomes[0].IsDegraded.Should().BeFalse();
    }

    [Fact]
    public async Task TryAcquireGateAsync_WhenPendingLeaseExpiresAfterCrash_NextWorkerReclaimsCleanly()
    {
        // Arrange
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 3, 13, 0, 0, TimeSpan.Zero));
        var cache = new PostgresDataSourceCache(_fixture.DataSource, clock, NullLogger<PostgresDataSourceCache>.Instance);

        var service = ServiceName.Create("MSFT_TICKER").Value;
        var selection = ServiceSourceSelection.Create(service, [DataSourceIds.Databento]);
        var etDate = new DateOnly(2026, 12, 3);
        var slot = TriggerTimeSlot.Create("09:00").Value;
        var promptHash = $"lease-{Guid.NewGuid():N}"[..16];

        // Act: Worker A acquires a 30s lease and "crashes" without calling MarkReady
        var workerAAcquire = await cache.TryAcquireCombinationGateAsync(
            selection, etDate, slot, promptHash, "worker-crashed", TimeSpan.FromSeconds(30));
        workerAAcquire.Kind.Should().Be(CacheLeaseOutcomeKind.Acquired);
        workerAAcquire.AttemptCount.Should().Be(1);

        // Before lease expires, Worker B sees PendingByOther
        clock.Advance(TimeSpan.FromSeconds(15));
        var beforeExpiry = await cache.TryAcquireCombinationGateAsync(
            selection, etDate, slot, promptHash, "worker-rescue", TimeSpan.FromSeconds(30));
        beforeExpiry.Kind.Should().Be(CacheLeaseOutcomeKind.PendingByOther);
        beforeExpiry.OwnerWorkerId.Should().Be("worker-crashed");

        // After lease expires, Worker B reclaims the stale lease cleanly
        clock.Advance(TimeSpan.FromSeconds(20));
        var reclaimed = await cache.TryAcquireCombinationGateAsync(
            selection, etDate, slot, promptHash, "worker-rescue", TimeSpan.FromSeconds(30));

        // Assert
        reclaimed.Kind.Should().Be(CacheLeaseOutcomeKind.Acquired);
        reclaimed.OwnerWorkerId.Should().Be("worker-rescue");
        reclaimed.AttemptCount.Should().Be(2);
    }

    [Fact]
    public async Task CombinationGate_EnforcesFailedCooldownMaxAttemptsAndDegradedShortTtl()
    {
        // Arrange
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 3, 14, 0, 0, TimeSpan.Zero));
        var cache = new PostgresDataSourceCache(_fixture.DataSource, clock, NullLogger<PostgresDataSourceCache>.Instance);

        var service = ServiceName.Create("NVDA_TICKER").Value;
        var selection = ServiceSourceSelection.Create(service, [DataSourceIds.Databento]);
        var etDate = new DateOnly(2026, 12, 3);
        var slot = TriggerTimeSlot.Create("10:00").Value;
        var promptHash = $"fail-{Guid.NewGuid():N}"[..16];

        // Attempt 1 fails with 30s cooldown
        var a1 = await cache.TryAcquireCombinationGateAsync(selection, etDate, slot, promptHash, "w1", TimeSpan.FromSeconds(30), maxAttempts: 3);
        a1.Kind.Should().Be(CacheLeaseOutcomeKind.Acquired);
        a1.AttemptCount.Should().Be(1);

        await cache.MarkCombinationFailedAsync(selection, etDate, slot, promptHash, "DeepSeek 503", TimeSpan.FromSeconds(30), ownerWorkerId: "w1");

        // Blocked during cooldown
        clock.Advance(TimeSpan.FromSeconds(10));
        var duringCooldown = await cache.TryAcquireCombinationGateAsync(selection, etDate, slot, promptHash, "w2", TimeSpan.FromSeconds(30), maxAttempts: 3);
        duringCooldown.Kind.Should().Be(CacheLeaseOutcomeKind.FailedCooldown);
        duringCooldown.AttemptCount.Should().Be(1);
        duringCooldown.ErrorMessage.Should().Be("DeepSeek 503");

        // Allowed after cooldown -> Attempt 2 fails
        clock.Advance(TimeSpan.FromSeconds(25));
        var a2 = await cache.TryAcquireCombinationGateAsync(selection, etDate, slot, promptHash, "w2", TimeSpan.FromSeconds(30), maxAttempts: 3);
        a2.Kind.Should().Be(CacheLeaseOutcomeKind.Acquired);
        a2.AttemptCount.Should().Be(2);
        await cache.MarkCombinationFailedAsync(selection, etDate, slot, promptHash, "DeepSeek 502", TimeSpan.FromSeconds(30), ownerWorkerId: "w2");

        // Allowed after cooldown -> Attempt 3 fails
        clock.Advance(TimeSpan.FromSeconds(35));
        var a3 = await cache.TryAcquireCombinationGateAsync(selection, etDate, slot, promptHash, "w3", TimeSpan.FromSeconds(30), maxAttempts: 3);
        a3.Kind.Should().Be(CacheLeaseOutcomeKind.Acquired);
        a3.AttemptCount.Should().Be(3);
        await cache.MarkCombinationFailedAsync(selection, etDate, slot, promptHash, "DeepSeek 504", TimeSpan.FromSeconds(30), ownerWorkerId: "w3");

        // Attempt 4 blocked even after cooldown because maxAttempts=3 reached
        clock.Advance(TimeSpan.FromSeconds(35));
        var a4 = await cache.TryAcquireCombinationGateAsync(selection, etDate, slot, promptHash, "w4", TimeSpan.FromSeconds(30), maxAttempts: 3);
        a4.Kind.Should().Be(CacheLeaseOutcomeKind.FailedCooldown);
        a4.AttemptCount.Should().Be(3);

        // Verify is_degraded respects short 10-min TTL and expires for clean recovery
        var degradedPromptHash = $"deg-{Guid.NewGuid():N}"[..16];
        var degradedAcquire = await cache.TryAcquireCombinationGateAsync(selection, etDate, slot, degradedPromptHash, "w-deg", TimeSpan.FromSeconds(30));
        degradedAcquire.Kind.Should().Be(CacheLeaseOutcomeKind.Acquired);

        var degradedReport = BuildSampleCombinationReport(service, selection.CanonicalDataSources, etDate, slot, degradedPromptHash, clock.GetUtcNow());
        await cache.MarkCombinationReadyAsync(degradedReport, TimeSpan.FromMinutes(10), isDegraded: true, ownerWorkerId: "w-deg");

        clock.Advance(TimeSpan.FromMinutes(5));
        var midHit = await cache.TryAcquireCombinationGateAsync(selection, etDate, slot, degradedPromptHash, "w-reader", TimeSpan.FromSeconds(30));
        midHit.Kind.Should().Be(CacheLeaseOutcomeKind.Hit);
        midHit.IsDegraded.Should().BeTrue();

        clock.Advance(TimeSpan.FromMinutes(6));
        var expiredState = await cache.GetCombinationGateStateAsync(selection, etDate, slot, degradedPromptHash);
        expiredState.Kind.Should().Be(CacheLeaseOutcomeKind.Missing);

        var absentState = await cache.GetRawGateStateAsync(DataSourceIds.Databento, service, new DateOnly(2099, 1, 1), slot);
        absentState.Kind.Should().Be(CacheLeaseOutcomeKind.Missing);

        var postExpiryAcquire = await cache.TryAcquireCombinationGateAsync(selection, etDate, slot, degradedPromptHash, "w-recover", TimeSpan.FromSeconds(30));
        postExpiryAcquire.Kind.Should().Be(CacheLeaseOutcomeKind.Acquired);
        postExpiryAcquire.AttemptCount.Should().Be(1);
    }

    [Fact]
    public async Task WebhookRunStore_WhenJobWaitsOnTwoRuns_ResumesOnlyAfterBothRunsReachTerminalState()
    {
        // Arrange
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 3, 15, 0, 0, TimeSpan.Zero));
        await using var dbContext = _fixture.CreateDbContext();
        var store = new PostgresWebhookRunStore(dbContext, _fixture.DataSource, clock);

        var run1Id = $"apify-run-{Guid.NewGuid():N}";
        var run2Id = $"apify-run-{Guid.NewGuid():N}";
        var jobId = Guid.NewGuid();
        var correlationId = Guid.NewGuid();
        var etDate = new DateOnly(2026, 12, 3);
        var slot = "11:00";

        await store.RegisterRunAsync(new InFlightWebhookRun
        {
            RunId = run1Id,
            DataSourceId = DataSourceIds.ApifySentiment,
            EtDate = etDate,
            TimeSlot = slot,
            DefaultDatasetId = "ds-1",
            ServicesJson = "[\"NVDA_TICKER\"]",
            Status = WebhookRunStatus.AwaitingWebhook,
            TimeoutAtUtc = clock.GetUtcNow().AddMinutes(10)
        });

        await store.RegisterRunAsync(new InFlightWebhookRun
        {
            RunId = run2Id,
            DataSourceId = DataSourceIds.ApifySentiment,
            EtDate = etDate,
            TimeSlot = slot,
            DefaultDatasetId = "ds-2",
            ServicesJson = "[\"MSFT_TICKER\"]",
            Status = WebhookRunStatus.AwaitingWebhook,
            TimeoutAtUtc = clock.GetUtcNow().AddMinutes(10)
        });

        // Attach waiter to both runs (and verify duplicate attach is idempotent)
        await store.AttachWaiterAsync(new WebhookJobWaiter
        {
            WaiterId = Guid.NewGuid(),
            RunId = run1Id,
            JobId = jobId,
            EtDate = etDate,
            TimeSlot = slot,
            CorrelationId = correlationId,
            ReleaseImmediately = false
        });
        await store.AttachWaiterAsync(new WebhookJobWaiter
        {
            WaiterId = Guid.NewGuid(),
            RunId = run1Id,
            JobId = jobId,
            EtDate = etDate,
            TimeSlot = slot,
            CorrelationId = correlationId,
            ReleaseImmediately = true
        });
        await store.AttachWaiterAsync(new WebhookJobWaiter
        {
            WaiterId = Guid.NewGuid(),
            RunId = run2Id,
            JobId = jobId,
            EtDate = etDate,
            TimeSlot = slot,
            CorrelationId = correlationId,
            ReleaseImmediately = false
        });

        // Act 1: Complete Run #1 while Run #2 is still AWAITING_WEBHOOK
        var run1Marked = await store.MarkRunCompletedAsync(run1Id);
        var readyAfterRun1 = await store.GetReadyJobsToResumeForRunAsync(run1Id);

        // Assert 1: Not ready yet!
        run1Marked.Should().BeTrue();
        readyAfterRun1.Should().BeEmpty();

        // Act 2: Complete Run #2
        var run2Marked = await store.MarkRunCompletedAsync(run2Id);
        var readyAfterRun2 = await store.GetReadyJobsToResumeForRunAsync(run2Id);

        // Assert 2: Job is now unblocked and preserves ReleaseImmediately=true across sibling waiters!
        run2Marked.Should().BeTrue();
        readyAfterRun2.Should().ContainSingle();
        readyAfterRun2[0].JobId.Should().Be(jobId);
        readyAfterRun2[0].EtDate.Should().Be(etDate);
        readyAfterRun2[0].TimeSlot.Should().Be(slot);
        readyAfterRun2[0].CorrelationId.Should().Be(correlationId);
        readyAfterRun2[0].ReleaseImmediately.Should().BeTrue();
    }

    [Fact]
    public async Task EmailQueueRepository_EnforcesUniqueSlotConstraintAndAtomicSingleWinnerSendingClaim()
    {
        // Arrange
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 3, 16, 0, 0, TimeSpan.Zero));
        await using var dbContext = _fixture.CreateDbContext();
        var userUuid = await CreateTestUserAsync(dbContext, "queue-test");
        var repo = new EmailQueueRepository(dbContext, _fixture.DataSource, clock);

        var jobId = Guid.NewGuid();
        var etDate = new DateOnly(2026, 12, 3);
        var slot = TriggerTimeSlot.Create("12:00").Value;
        var releaseAtUtc = clock.GetUtcNow().AddMinutes(15);

        // Upsert twice for same (job_id, et_date, time_slot) -> single unique row
        var firstUpsert = await repo.UpsertQueuedAsync(new EmailQueueItem
        {
            QueueId = Guid.NewGuid(),
            JobId = jobId,
            UserUuid = userUuid,
            EtDate = etDate,
            TimeSlot = slot.Value,
            RecipientEmail = "subscriber@example.com",
            Subject = "First Render",
            RawMime = "MIME-V1",
            ServiceCount = 2,
            IsDegraded = false,
            ReleaseAtUtc = releaseAtUtc
        });

        var secondUpsert = await repo.UpsertQueuedAsync(new EmailQueueItem
        {
            QueueId = Guid.NewGuid(),
            JobId = jobId,
            UserUuid = userUuid,
            EtDate = etDate,
            TimeSlot = slot.Value,
            RecipientEmail = "subscriber@example.com",
            Subject = "Updated Render",
            RawMime = "MIME-V2",
            ServiceCount = 2,
            IsDegraded = false,
            ReleaseAtUtc = releaseAtUtc
        });

        firstUpsert.ShouldReleaseImmediately.Should().BeFalse();
        secondUpsert.Item.QueueId.Should().Be(firstUpsert.Item.QueueId);
        secondUpsert.Item.RawMime.Should().Be("MIME-V2");

        var rowCount = await dbContext.EmailQueue.CountAsync(e => e.JobId == jobId && e.EtDate == etDate && e.TimeSlot == slot.Value);
        rowCount.Should().Be(1);

        // Act: 5 concurrent Release Gate workers call TryClaimForSendingAsync
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var claimTasks = Enumerable.Range(1, 5)
            .Select(async _ =>
            {
                await startGate.Task;
                await using var scopedDb = _fixture.CreateDbContext();
                var scopedRepo = new EmailQueueRepository(scopedDb, _fixture.DataSource, clock);
                return await scopedRepo.TryClaimForSendingAsync(jobId, etDate, slot);
            })
            .ToArray();

        startGate.SetResult();
        var claimed = await Task.WhenAll(claimTasks);

        // Assert: Strictly 1 winner transitions QUEUED -> SENDING
        var winners = claimed.Where(c => c is not null).ToList();
        winners.Should().ContainSingle();
        winners[0]!.Status.Should().Be(EmailQueueStatus.Sending);
        winners[0]!.RawMime.Should().Be("MIME-V2");

        // Mark SENT and verify subsequent UpsertQueuedAsync never overwrites a SENT email
        await repo.MarkSentAsync(winners[0]!.QueueId, "ses-msg-12345", clock.GetUtcNow());

        var afterSentUpsert = await repo.UpsertQueuedAsync(new EmailQueueItem
        {
            QueueId = Guid.NewGuid(),
            JobId = jobId,
            UserUuid = userUuid,
            EtDate = etDate,
            TimeSlot = slot.Value,
            RecipientEmail = "subscriber@example.com",
            Subject = "Attempted Overwrite",
            RawMime = "MIME-OVERWRITE",
            ServiceCount = 2,
            ReleaseAtUtc = releaseAtUtc
        }, releaseImmediatelyRequested: true);

        afterSentUpsert.Item.Status.Should().Be(EmailQueueStatus.Sent);
        afterSentUpsert.Item.Subject.Should().Be("Updated Render");
        afterSentUpsert.ShouldReleaseImmediately.Should().BeFalse();

        // Also verify late-arrival RELEASE_REQUESTED triggers immediate release when MIME arrives within grace window
        var lateJobId = Guid.NewGuid();
        var placeholder = await repo.UpsertReleaseRequestedAsync(
            lateJobId,
            userUuid,
            etDate,
            slot,
            "subscriber@example.com",
            releaseAtUtc: clock.GetUtcNow(),
            releaseGraceUntilUtc: clock.GetUtcNow().AddMinutes(20));
        placeholder.Should().NotBeNull();
        placeholder!.Status.Should().Be(EmailQueueStatus.ReleaseRequested);

        var lateRender = await repo.UpsertQueuedAsync(new EmailQueueItem
        {
            QueueId = Guid.NewGuid(),
            JobId = lateJobId,
            UserUuid = userUuid,
            EtDate = etDate,
            TimeSlot = slot.Value,
            RecipientEmail = "subscriber@example.com",
            Subject = "Late Arriving Digest",
            RawMime = "MIME-LATE",
            ServiceCount = 1,
            ReleaseAtUtc = clock.GetUtcNow()
        });

        lateRender.Item.Status.Should().Be(EmailQueueStatus.ReleaseRequested);
        lateRender.ShouldReleaseImmediately.Should().BeTrue();
    }

    [Fact]
    public async Task CacheControlCleanup_DeletesExpiredCachesReclaimsStaleLeasesAndStripsOldSentMimePreservingAuditMetadata()
    {
        // Arrange
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
        await using var dbContext = _fixture.CreateDbContext();
        var userUuid = await CreateTestUserAsync(dbContext, "cleanup-test");

        var cache = new PostgresDataSourceCache(_fixture.DataSource, clock, NullLogger<PostgresDataSourceCache>.Instance);
        var emailRepo = new EmailQueueRepository(dbContext, _fixture.DataSource, clock);

        var etDateExpired = new DateOnly(2026, 12, 1);
        var etDateActive = new DateOnly(2026, 12, 20);
        var slot = TriggerTimeSlot.Create("13:00").Value;
        var nvda = ServiceName.Create("NVDA_TICKER").Value;
        var msft = ServiceName.Create("MSFT_TICKER").Value;

        // Seed 1 expired raw row + 1 active raw row + 1 stale PENDING raw row
        await cache.MarkRawReadyAsync(
            new DataSourceRawPayload(DataSourceIds.Databento, nvda, etDateExpired, slot, "{}", clock.GetUtcNow().AddHours(-2)),
            TimeSpan.FromSeconds(1));
        await cache.MarkRawReadyAsync(
            new DataSourceRawPayload(DataSourceIds.Databento, nvda, etDateActive, slot, "{}", clock.GetUtcNow()),
            TimeSpan.FromHours(12));
        await cache.TryAcquireRawGateAsync(
            DataSourceIds.ApifySentiment, msft, etDateActive, slot, "worker-stale-raw", TimeSpan.FromSeconds(1));

        // Seed 1 expired combination row + 1 active combination row + 1 stale PENDING combination row
        var comboSel = ServiceSourceSelection.Create(nvda, [DataSourceIds.Databento]);
        var expiredPromptHash = $"exp-{Guid.NewGuid():N}"[..12];
        var activePromptHash = $"act-{Guid.NewGuid():N}"[..12];
        var stalePromptHash = $"stl-{Guid.NewGuid():N}"[..12];

        await cache.MarkCombinationReadyAsync(
            BuildSampleCombinationReport(nvda, comboSel.CanonicalDataSources, etDateExpired, slot, expiredPromptHash, clock.GetUtcNow()),
            TimeSpan.FromSeconds(1));
        await cache.MarkCombinationReadyAsync(
            BuildSampleCombinationReport(nvda, comboSel.CanonicalDataSources, etDateActive, slot, activePromptHash, clock.GetUtcNow()),
            TimeSpan.FromHours(12));
        await cache.TryAcquireCombinationGateAsync(
            comboSel, etDateActive, slot, stalePromptHash, "worker-stale-combo", TimeSpan.FromSeconds(1));

        // Seed old SENT email (15 days ago), recent SENT email (2 days ago), and expired RELEASE_REQUESTED grace row
        var oldSentJobId = Guid.NewGuid();
        var recentSentJobId = Guid.NewGuid();
        var missedJobId = Guid.NewGuid();

        var oldSent = await emailRepo.UpsertQueuedAsync(new EmailQueueItem
        {
            QueueId = Guid.NewGuid(),
            JobId = oldSentJobId,
            UserUuid = userUuid,
            EtDate = new DateOnly(2026, 12, 5),
            TimeSlot = slot.Value,
            RecipientEmail = "audit@example.com",
            Subject = "Old Sent Digest",
            RawMime = "LARGE-OLD-MIME-BODY",
            ServiceCount = 3,
            IsDegraded = true,
            ReleaseAtUtc = clock.GetUtcNow().AddDays(-15)
        });
        await emailRepo.MarkSentAsync(oldSent.Item.QueueId, "ses-old-001", clock.GetUtcNow().AddDays(-15));

        var recentSent = await emailRepo.UpsertQueuedAsync(new EmailQueueItem
        {
            QueueId = Guid.NewGuid(),
            JobId = recentSentJobId,
            UserUuid = userUuid,
            EtDate = new DateOnly(2026, 12, 18),
            TimeSlot = slot.Value,
            RecipientEmail = "audit@example.com",
            Subject = "Recent Sent Digest",
            RawMime = "RECENT-MIME-BODY",
            ServiceCount = 2,
            IsDegraded = false,
            ReleaseAtUtc = clock.GetUtcNow().AddDays(-2)
        });
        await emailRepo.MarkSentAsync(recentSent.Item.QueueId, "ses-recent-002", clock.GetUtcNow().AddDays(-2));

        await emailRepo.UpsertReleaseRequestedAsync(
            missedJobId,
            userUuid,
            etDateActive,
            slot,
            "audit@example.com",
            releaseAtUtc: clock.GetUtcNow().AddMinutes(-30),
            releaseGraceUntilUtc: clock.GetUtcNow().AddMinutes(-10));

        // Advance clock by 5 seconds so 1s TTLs and 1s leases expire
        clock.Advance(TimeSpan.FromSeconds(5));

        // Act
        var rawDeleted = await cache.DeleteExpiredRawBatchAsync(batchSize: 1000);
        var comboDeleted = await cache.DeleteExpiredCombinationBatchAsync(batchSize: 1000);
        var reclaimed = await cache.ReclaimStalePendingLeasesAsync();
        var strippedMimeCount = await emailRepo.StripExpiredSentMimeBodiesAsync(clock.GetUtcNow().AddDays(-14), batchSize: 1000);
        var missedCount = await emailRepo.MarkExpiredGraceWindowsAsMissedAsync(clock.GetUtcNow());

        // Assert
        rawDeleted.Should().BeGreaterThanOrEqualTo(1);
        comboDeleted.Should().BeGreaterThanOrEqualTo(1);
        reclaimed.RawReclaimedCount.Should().BeGreaterThanOrEqualTo(1);
        reclaimed.CombinationReclaimedCount.Should().BeGreaterThanOrEqualTo(1);
        strippedMimeCount.Should().BeGreaterThanOrEqualTo(1);
        missedCount.Should().BeGreaterThanOrEqualTo(1);

        // Unexpired cache entries remain intact
        (await cache.GetRawGateStateAsync(DataSourceIds.Databento, nvda, etDateActive, slot)).Kind
            .Should().Be(CacheLeaseOutcomeKind.Hit);
        (await cache.GetCombinationGateStateAsync(comboSel, etDateActive, slot, activePromptHash)).Kind
            .Should().Be(CacheLeaseOutcomeKind.Hit);

        // Reclaimed stale PENDING rows transitioned cleanly to FAILED with immediate retry_after_utc
        var reclaimedRaw = await cache.GetRawGateStateAsync(DataSourceIds.ApifySentiment, msft, etDateActive, slot);
        reclaimedRaw.Kind.Should().Be(CacheLeaseOutcomeKind.FailedCooldown);
        reclaimedRaw.ErrorMessage.Should().Contain("Reclaimed");

        // Old SENT email has RawMime stripped while preserving audit metadata; recent SENT retains RawMime
        await using var verifyDb = _fixture.CreateDbContext();
        var oldRow = await verifyDb.EmailQueue.AsNoTracking().SingleAsync(e => e.QueueId == oldSent.Item.QueueId);
        oldRow.RawMime.Should().BeNull();
        oldRow.Subject.Should().Be("Old Sent Digest");
        oldRow.ServiceCount.Should().Be(3);
        oldRow.IsDegraded.Should().BeTrue();
        oldRow.SesMessageId.Should().Be("ses-old-001");
        oldRow.SentAtUtc.Should().NotBeNull();

        var recentRow = await verifyDb.EmailQueue.AsNoTracking().SingleAsync(e => e.QueueId == recentSent.Item.QueueId);
        recentRow.RawMime.Should().Be("RECENT-MIME-BODY");

        var missedRow = await verifyDb.EmailQueue.AsNoTracking().SingleAsync(e => e.JobId == missedJobId);
        missedRow.Status.Should().Be(EmailQueueStatus.MissedWindow);

        var history = await emailRepo.GetUserHistoryAsync(userUuid);
        history.Summary.TotalSent.Should().Be(2);
        history.Summary.LastSentAtUtc.Should().Be(recentRow.SentAtUtc);
        history.Items.Should().OnlyContain(i => i.RawMime == null);
    }

    private async Task<char> GetTablePersistenceAsync(string tableName)
    {
        await using var conn = await _fixture.DataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT c.relpersistence::text
            FROM pg_class c
            INNER JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relname = @table_name;
            """,
            conn);
        cmd.Parameters.AddWithValue("table_name", tableName);
        var result = (string?)await cmd.ExecuteScalarAsync();
        result.Should().NotBeNullOrWhiteSpace();
        return result![0];
    }

    private static async Task<Guid> CreateTestUserAsync(StockEmailDbContext dbContext, string prefix)
    {
        var userId = Guid.NewGuid();
        var userName = $"{prefix}-{userId:N}"[..24];
        var email = $"{userName}@example.com";

        dbContext.IdentityUsers.Add(new ApplicationUser
        {
            Id = userId,
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            SecurityStamp = Guid.NewGuid().ToString()
        });

        dbContext.Users.Add(new User
        {
            Uuid = userId,
            UserName = userName,
            Email = email,
            SubscriptionPlan = "Free",
            CreatedAtUtc = DateTimeOffset.UtcNow
        });

        await dbContext.SaveChangesAsync();
        return userId;
    }

    private static ServiceCombinationReport BuildSampleCombinationReport(
        ServiceName service,
        IReadOnlyList<string> canonicalSources,
        DateOnly etDate,
        TriggerTimeSlot slot,
        string promptHash,
        DateTimeOffset generatedAtUtc)
    {
        var ticker = TickerSymbol.Create("NVDA").Value;
        var priceSnapshot = new StockPriceSnapshot(
            Ticker: ticker,
            BarTimestampUtc: generatedAtUtc,
            Open: 141.20m,
            High: 146.10m,
            Low: 140.50m,
            Close: 145.67m,
            PreviousClose: 142.00m,
            DailyChangePercent: 2.58m,
            Volume: 51_200_000L);

        var rawPayload = new DataSourceRawPayload(
            DataSourceId: DataSourceIds.Databento,
            Service: service,
            EtDate: etDate,
            TimeSlot: slot,
            RawJson: "{\"close\":145.67}",
            FetchedAtUtc: generatedAtUtc,
            PriceSnapshot: priceSnapshot);

        var analysis = new ModularLlmReport(
            Headline: "NVIDIA rallies on strong volume",
            Summary: "NVDA gained 2.58% closing at 145.67.",
            KeyTakeaways: ["Closed near intraday highs", "Volume above average"],
            WatchItems: ["Watch 146.50 resistance"],
            OverallSignal: "Bullish",
            SentimentScore: 78,
            ModelUsed: "deepseek-chat");

        return new ServiceCombinationReport(
            Service: service,
            CanonicalDataSources: canonicalSources,
            EtDate: etDate,
            TimeSlot: slot,
            PromptHash: promptHash,
            Analysis: analysis,
            RawPayloads: [rawPayload],
            GeneratedAtUtc: generatedAtUtc);
    }
}
