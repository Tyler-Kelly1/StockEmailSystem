using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;
using NSubstitute;
using StockEmailSystem.DataBuilder.Workers;
using StockEmailSystem.DataService.Abstractions;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.DataRequestSystem;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.DataService.NLP;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.EmailDelivery.Configuration;
using StockEmailSystem.EmailDelivery.Delivery;
using StockEmailSystem.EmailDelivery.Queue;
using StockEmailSystem.EmailFactory.Configuration;
using StockEmailSystem.EmailFactory.Rendering;
using StockEmailSystem.Infrastructure.Caching;
using StockEmailSystem.Infrastructure.Identity;
using StockEmailSystem.Infrastructure.Persistence.Repositories;
using StockEmailSystem.IntegrationTests.Fixtures;

namespace StockEmailSystem.IntegrationTests;

[Collection(PostgresIntegrationCollection.Name)]
public sealed class V3PipelineEndToEndIntegrationTests
{
    private readonly PostgresContainerFixture _fixture;

    public V3PipelineEndToEndIntegrationTests(PostgresContainerFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task MultiWebhookFanInAndGracefulDegradation_YieldsResumesRendersDegradedMimeAndDeliversIdempotently()
    {
        // Arrange: Create real user + job in PostgreSQL with NVDA_TICKER & MSFT_TICKER (both Databento + ApifySentiment)
        var timeProvider = new MutableTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 45, 0, TimeSpan.Zero));
        var etDate = new DateOnly(2026, 12, 3);
        var slot = TriggerTimeSlot.Create("08:00").Value;
        var userUuid = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var correlationId = Guid.NewGuid();

        await using (var seedDb = _fixture.CreateDbContext())
        {
            seedDb.IdentityUsers.Add(new ApplicationUser
            {
                Id = userUuid,
                UserName = $"pipeline_{userUuid:N}",
                NormalizedUserName = $"PIPELINE_{userUuid:N}".ToUpperInvariant(),
                Email = $"pipeline_{userUuid:N}@example.com",
                NormalizedEmail = $"PIPELINE_{userUuid:N}@EXAMPLE.COM",
                SecurityStamp = Guid.NewGuid().ToString("D")
            });

            seedDb.Users.Add(new User
            {
                Uuid = userUuid,
                UserName = $"pipeline_{userUuid:N}",
                Email = $"pipeline_{userUuid:N}@example.com",
                SubscriptionPlan = "Pro",
                CreatedAtUtc = timeProvider.GetUtcNow()
            });

            var job = new UserJob
            {
                JobId = jobId,
                Uuid = userUuid,
                TriggerTimeStamp = "08:00",
                DisplayName = "Multi-Webhook Digest",
                IsEnabled = true,
                UpdatedAtUtc = timeProvider.GetUtcNow(),
                SelectedServices =
                [
                    new UserSelectedService
                    {
                        Uuid = userUuid, JobId = jobId, Service = "NVDA_TICKER", DisplayOrder = 0,
                        SelectedSources =
                        [
                            new UserSelectedSource { Uuid = userUuid, JobId = jobId, Service = "NVDA_TICKER", DataSource = DataSourceIds.Databento },
                            new UserSelectedSource { Uuid = userUuid, JobId = jobId, Service = "NVDA_TICKER", DataSource = DataSourceIds.ApifySentiment }
                        ]
                    },
                    new UserSelectedService
                    {
                        Uuid = userUuid, JobId = jobId, Service = "MSFT_TICKER", DisplayOrder = 1,
                        SelectedSources =
                        [
                            new UserSelectedSource { Uuid = userUuid, JobId = jobId, Service = "MSFT_TICKER", DataSource = DataSourceIds.Databento },
                            new UserSelectedSource { Uuid = userUuid, JobId = jobId, Service = "MSFT_TICKER", DataSource = DataSourceIds.ApifySentiment }
                        ]
                    }
                ]
            };

            seedDb.UserJobs.Add(job);
            await seedDb.SaveChangesAsync();
        }

        // Real PostgreSQL V3 components
        await using var db = _fixture.CreateDbContext();
        var cache = new PostgresDataSourceCache(_fixture.DataSource, timeProvider, NullLogger<PostgresDataSourceCache>.Instance);
        var webhookStore = new PostgresWebhookRunStore(db, _fixture.DataSource, timeProvider);
        var queueRepo = new EmailQueueRepository(db, _fixture.DataSource, timeProvider);
        var jobRepo = new UserJobRepository(db, timeProvider);

        // Stub external APIs (Databento sync, Apify async webhook, DeepSeek LLM, SES delivery)
        var databentoStub = Substitute.For<IDataSourceClient>();
        databentoStub.Metadata.Returns(new DataSourceMetadata(DataSourceIds.Databento, "https://databento", "Read OHLCV", false, TimeSpan.FromHours(12)));
        databentoStub.CanHandleService(Arg.Any<ServiceName>()).Returns(true);
        databentoStub.FetchAsync(Arg.Any<DataSourceFetchRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var req = ci.Arg<DataSourceFetchRequest>();
                var map = new Dictionary<ServiceName, DataSourceRawPayload>();
                foreach (var svc in req.Services)
                {
                    svc.TryExtractTicker(out var ticker);
                    map[svc] = new DataSourceRawPayload(
                        DataSourceIds.Databento, svc, req.EtDate, req.TimeSlot,
                        "{\"close\":150.25}", timeProvider.GetUtcNow(),
                        PriceSnapshot: new StockPriceSnapshot(ticker, timeProvider.GetUtcNow(), 148m, 152m, 147m, 150.25m, 148m, 1.52m, 1_000_000L));
                }

                return new DataSourceFetchBatchResult(map);
            });

        var runNvda = $"run-nvda-{Guid.NewGuid():N}";
        var runMsft = $"run-msft-{Guid.NewGuid():N}";
        var apifyDataClientStub = Substitute.For<IDataSourceClient>();
        apifyDataClientStub.Metadata.Returns(new DataSourceMetadata(DataSourceIds.ApifySentiment, "https://apify", "Read sentiment", true, TimeSpan.FromHours(3)));
        apifyDataClientStub.CanHandleService(Arg.Any<ServiceName>()).Returns(true);
        apifyDataClientStub.FetchAsync(Arg.Any<DataSourceFetchRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var svc = ci.Arg<DataSourceFetchRequest>().Services[0].Value;
                var runId = svc == "NVDA_TICKER" ? runNvda : runMsft;
                return new DataSourceFetchBatchResult(
                    new Dictionary<ServiceName, DataSourceRawPayload>(),
                    PendingWebhookRunId: runId,
                    PendingDefaultDatasetId: $"ds-{runId}");
            });

        var router = new DataRequestRouter([databentoStub, apifyDataClientStub]);
        var summarizer = Substitute.For<IDeepSeekSummarizerClient>();
        summarizer.SummarizeCombinationAsync(
                Arg.Any<ServiceName>(), Arg.Any<DateOnly>(), Arg.Any<TriggerTimeSlot>(),
                Arg.Any<IReadOnlyList<DataSourceRawPayload>>(), Arg.Any<IReadOnlyList<DataSourceMetadata>>(),
                Arg.Any<IReadOnlyList<string>?>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var svc = ci.ArgAt<ServiceName>(0);
                var unavailable = ci.ArgAt<IReadOnlyList<string>?>(5);
                var headline = unavailable is { Count: > 0 }
                    ? $"{svc.Value} Partial Update"
                    : $"{svc.Value} Full Update";
                return new ModularLlmReport(headline, "Synthesized summary.", ["Point 1"], [], "BULLISH", 78, "deepseek-chat");
            });

        var promptProvider = new ConfigPromptVersionProvider(Options.Create(new DataSourcesOptions()), Options.Create(new ModelSettings()));
        var resolver = new DataServiceResolver(
            cache, webhookStore, router, summarizer, Options.Create(new ApifyOptions()), timeProvider, NullLogger<DataServiceResolver>.Instance);
        var mimeBuilder = new MimeDigestBuilder(Options.Create(new EmailFactoryOptions()));
        var resumedJobs = new List<(Guid JobId, DateOnly EtDate, string Slot, Guid CorrelationId, bool ReleaseImmediately)>();
        var enqueuer = Substitute.For<IJobEnqueuer>();
        enqueuer.EnqueueUserJob(Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<bool>())
            .Returns(ci =>
            {
                resumedJobs.Add((ci.ArgAt<Guid>(0), ci.ArgAt<DateOnly>(1), ci.ArgAt<string>(2), ci.ArgAt<Guid>(3), ci.ArgAt<bool>(4)));
                return "hf-resumed";
            });

        var worker = new JobServiceWorker(
            jobRepo, cache, resolver, webhookStore, mimeBuilder, queueRepo, promptProvider, enqueuer, timeProvider, NullLogger<JobServiceWorker>.Instance);

        // Act 1: Initial worker run fetches Databento sync, starts BOTH Apify runs, releases combination leases, and yields
        var pass1 = await worker.ExecuteUserJobAsync(jobId, etDate, "08:00", correlationId, releaseImmediately: false);
        pass1.Outcome.Should().Be(JobWorkerOutcomeKind.AwaitingWebhooks);
        resumedJobs.Should().BeEmpty();

        // Act 2: Webhook 1 (NVDA) succeeds -> still waiting on MSFT, so job must NOT resume yet
        var apifyApiStub = Substitute.For<IApifyClient>();
        var nvdaTicker = TickerSymbol.Create("NVDA").Value;
        apifyApiStub.GetDatasetItemsAsync($"ds-{runNvda}", Arg.Any<CancellationToken>())
            .Returns(new Dictionary<TickerSymbol, SentimentPayload>
            {
                [nvdaTicker] = new SentimentPayload(nvdaTicker, "NVIDIA", 1, 800, 2100, 2, 600, 33.33m, 1, 2.625m, "BULLISH", "reddit", timeProvider.GetUtcNow())
            });

        var webhookProcessor = new WebhookCompletionProcessor(
            webhookStore, cache, apifyApiStub, router, enqueuer, timeProvider, NullLogger<WebhookCompletionProcessor>.Instance);

        var hook1 = await webhookProcessor.HandleWebhookAsync(new ApifyWebhookPayload(RunId: runNvda, Status: "SUCCEEDED"));
        hook1.Matched.Should().BeTrue();
        resumedJobs.Should().BeEmpty("job is still waiting on MSFT webhook run");

        // Act 3: Webhook 2 (MSFT) FAILS -> now both runs are terminal -> job resumes once!
        var hook2 = await webhookProcessor.HandleWebhookAsync(new ApifyWebhookPayload(RunId: runMsft, Status: "FAILED"));
        hook2.Matched.Should().BeTrue();
        resumedJobs.Should().ContainSingle(r => r.JobId == jobId && r.CorrelationId == correlationId);

        // Act 4: Resumed worker run synthesizes NVDA (healthy) + MSFT (gracefully degraded with Databento only) -> queues MIME
        var pass2 = await worker.ExecuteUserJobAsync(jobId, etDate, "08:00", correlationId, releaseImmediately: false);
        pass2.Outcome.Should().Be(JobWorkerOutcomeKind.Queued);
        pass2.RenderedServiceCount.Should().Be(2);
        pass2.DegradedServiceCount.Should().Be(1);

        // Verify MSFT combination cache row is marked is_degraded = true with ~10m TTL
        var msftCombo = await db.CombinationCache.AsNoTracking()
            .FirstAsync(c => c.Service == "MSFT_TICKER" && c.EtDate == etDate && c.TimeSlot == "08:00");
        msftCombo.IsDegraded.Should().BeTrue();
        (msftCombo.ExpiresAtUtc - timeProvider.GetUtcNow()).Should().BeCloseTo(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(5));

        // Verify queued MIME contains degraded badge for MSFT + full data for NVDA
        var queuedRow = await db.EmailQueue.AsNoTracking()
            .FirstAsync(q => q.JobId == jobId && q.EtDate == etDate && q.TimeSlot == "08:00");
        queuedRow.Status.Should().Be(EmailQueueStatus.Queued);
        queuedRow.IsDegraded.Should().BeTrue();
        queuedRow.RawMime.Should().NotBeNullOrWhiteSpace();

        using var mimeStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(queuedRow.RawMime!));
        var parsedMime = await MimeMessage.LoadAsync(mimeStream);
        parsedMime.HtmlBody.Should().Contain("Partial data &mdash; unavailable: ApifySentiment");
        parsedMime.HtmlBody.Should().Contain("Social Sentiment (ApifySentiment)");

        // Act 5: Release Gate delivers once via SES and skips duplicate release idempotently
        var sesClientStub = Substitute.For<IEmailDeliveryClient>();
        sesClientStub.SendRawMimeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns("ses-e2e-msg-1");

        var deliveryOpts = Options.Create(new EmailDeliveryOptions { MaxSendsPerSecond = 10, EnableEmailDelivery = true });
        using var limiter = new SesTokenBucketRateLimiter(deliveryOpts);
        var releaseGate = new ReleaseGateService(
            queueRepo, jobRepo, sesClientStub, limiter, deliveryOpts, timeProvider, NullLogger<ReleaseGateService>.Instance);

        var sentFirst = await releaseGate.ReleaseSingleJobAsync(jobId, etDate, slot);
        var sentSecond = await releaseGate.ReleaseSingleJobAsync(jobId, etDate, slot);

        sentFirst.Should().BeTrue();
        sentSecond.Should().BeFalse("atomic QUEUED -> SENDING claim prevents duplicate SES sends");

        var sentRow = await db.EmailQueue.AsNoTracking()
            .FirstAsync(q => q.JobId == jobId && q.EtDate == etDate && q.TimeSlot == "08:00");
        sentRow.Status.Should().Be(EmailQueueStatus.Sent);
        sentRow.SesMessageId.Should().Be("ses-e2e-msg-1");
    }
}
