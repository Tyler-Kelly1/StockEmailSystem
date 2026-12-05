using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.DataRequestSystem;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.DataService.NLP;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.UnitTests;

public sealed class DataServiceResolverTests
{
    private static readonly DateOnly EtDate = new(2026, 12, 3);
    private static readonly TriggerTimeSlot Slot = TriggerTimeSlot.Create("08:00").Value;
    private static readonly ServiceName Nvda = ServiceName.Create("NVDA_TICKER").Value;
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 3, 13, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ResolveSelectionAsync_WhenOneOfTwoSourcesFails_DegradesGracefullyWithTenMinuteTtl()
    {
        // Arrange
        var cache = Substitute.For<IDistributedDataCache>();
        var webhookStore = Substitute.For<IWebhookRunStore>();
        var summarizer = Substitute.For<IDeepSeekSummarizerClient>();

        var databentoClient = CreateStubClient(DataSourceIds.Databento, usesWebhook: false, TimeSpan.FromHours(12));
        var apifyClient = CreateStubClient(DataSourceIds.ApifySentiment, usesWebhook: true, TimeSpan.FromHours(3));
        var router = new DataRequestRouter([databentoClient, apifyClient]);

        var databentoPayload = new DataSourceRawPayload(
            DataSourceIds.Databento, Nvda, EtDate, Slot, "{\"close\":142.50}", NowUtc);

        cache.TryAcquireRawGateAsync(DataSourceIds.Databento, Nvda, EtDate, Slot, Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CacheLeaseOutcome<DataSourceRawPayload>(CacheLeaseOutcomeKind.Hit, databentoPayload));

        cache.TryAcquireRawGateAsync(DataSourceIds.ApifySentiment, Nvda, EtDate, Slot, Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CacheLeaseOutcome<DataSourceRawPayload>(CacheLeaseOutcomeKind.FailedCooldown, ErrorMessage: "Apify timed out"));

        summarizer.SummarizeCombinationAsync(
                Nvda,
                EtDate,
                Slot,
                Arg.Any<IReadOnlyList<DataSourceRawPayload>>(),
                Arg.Any<IReadOnlyList<DataSourceMetadata>>(),
                Arg.Any<IReadOnlyList<string>?>(),
                Arg.Any<CancellationToken>())
            .Returns(new ModularLlmReport("NVDA Partial", "Price only", ["$142.50"], [], "BULLISH", 70, "deepseek-chat"));

        var resolver = new DataServiceResolver(
            cache,
            webhookStore,
            router,
            summarizer,
            Options.Create(new ApifyOptions()),
            new FixedTimeProvider(NowUtc),
            NullLogger<DataServiceResolver>.Instance);

        var selection = ServiceSourceSelection.Create(Nvda, [DataSourceIds.Databento, DataSourceIds.ApifySentiment]);

        // Act
        var result = await resolver.ResolveSelectionAsync(selection, EtDate, Slot, Guid.NewGuid(), "hash1", "worker-1");

        // Assert
        result.Outcome.Should().Be(DataServiceResolveOutcomeKind.Resolved);
        result.IsDegraded.Should().BeTrue();
        result.DegradedSources.Should().ContainSingle().Which.Should().Be(DataSourceIds.ApifySentiment);
        result.RecommendedTtl.Should().Be(TimeSpan.FromMinutes(10));
        result.Report.Should().NotBeNull();
        result.Report!.RawPayloads.Should().ContainSingle(p => p.DataSourceId == DataSourceIds.Databento);

        await summarizer.Received(1).SummarizeCombinationAsync(
            Nvda,
            EtDate,
            Slot,
            Arg.Is<IReadOnlyList<DataSourceRawPayload>>(list => list.Count == 1),
            Arg.Is<IReadOnlyList<DataSourceMetadata>>(meta => meta.Count == 1 && meta[0].DataSourceId == DataSourceIds.Databento),
            Arg.Is<IReadOnlyList<string>?>(u => u != null && u.Contains(DataSourceIds.ApifySentiment)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveSelectionAsync_WhenWebhookPendingByOther_JoinsExistingRunWithoutStartingDuplicate()
    {
        // Arrange
        var cache = Substitute.For<IDistributedDataCache>();
        var webhookStore = Substitute.For<IWebhookRunStore>();
        var summarizer = Substitute.For<IDeepSeekSummarizerClient>();

        var apifyClient = CreateStubClient(DataSourceIds.ApifySentiment, usesWebhook: true, TimeSpan.FromHours(3));
        var router = new DataRequestRouter([apifyClient]);

        cache.TryAcquireRawGateAsync(DataSourceIds.ApifySentiment, Nvda, EtDate, Slot, Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CacheLeaseOutcome<DataSourceRawPayload>(CacheLeaseOutcomeKind.PendingByOther, OwnerWorkerId: "worker-a"));

        webhookStore.FindActiveRunForServiceAsync(DataSourceIds.ApifySentiment, Nvda, EtDate, Slot, Arg.Any<CancellationToken>())
            .Returns(new InFlightWebhookRun
            {
                RunId = "existing-run-999",
                DataSourceId = DataSourceIds.ApifySentiment,
                EtDate = EtDate,
                TimeSlot = Slot.Value,
                Status = WebhookRunStatus.AwaitingWebhook
            });

        var resolver = new DataServiceResolver(
            cache,
            webhookStore,
            router,
            summarizer,
            Options.Create(new ApifyOptions()),
            new FixedTimeProvider(NowUtc),
            NullLogger<DataServiceResolver>.Instance);

        var selection = ServiceSourceSelection.Create(Nvda, [DataSourceIds.ApifySentiment]);

        // Act
        var result = await resolver.ResolveSelectionAsync(selection, EtDate, Slot, Guid.NewGuid(), "hash1", "worker-b");

        // Assert
        result.Outcome.Should().Be(DataServiceResolveOutcomeKind.AwaitingWebhooks);
        result.PendingWebhookRunIds.Should().ContainSingle().Which.Should().Be("existing-run-999");

        await apifyClient.DidNotReceive().FetchAsync(Arg.Any<DataSourceFetchRequest>(), Arg.Any<CancellationToken>());
        await summarizer.DidNotReceive().SummarizeCombinationAsync(
            Arg.Any<ServiceName>(), Arg.Any<DateOnly>(), Arg.Any<TriggerTimeSlot>(),
            Arg.Any<IReadOnlyList<DataSourceRawPayload>>(), Arg.Any<IReadOnlyList<DataSourceMetadata>>(),
            Arg.Any<IReadOnlyList<string>?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveSelectionAsync_WhenWebhookAcquired_ExtendsLeaseRegistersRunAndYields()
    {
        // Arrange
        var cache = Substitute.For<IDistributedDataCache>();
        var webhookStore = Substitute.For<IWebhookRunStore>();
        var summarizer = Substitute.For<IDeepSeekSummarizerClient>();

        var apifyClient = CreateStubClient(DataSourceIds.ApifySentiment, usesWebhook: true, TimeSpan.FromHours(3));
        apifyClient.FetchAsync(Arg.Any<DataSourceFetchRequest>(), Arg.Any<CancellationToken>())
            .Returns(new DataSourceFetchBatchResult(
                new Dictionary<ServiceName, DataSourceRawPayload>(),
                PendingWebhookRunId: "new-run-777",
                PendingDefaultDatasetId: "ds-777"));

        var router = new DataRequestRouter([apifyClient]);

        cache.TryAcquireRawGateAsync(DataSourceIds.ApifySentiment, Nvda, EtDate, Slot, "worker-1", Arg.Any<TimeSpan>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CacheLeaseOutcome<DataSourceRawPayload>(CacheLeaseOutcomeKind.Acquired, OwnerWorkerId: "worker-1"));

        var resolver = new DataServiceResolver(
            cache,
            webhookStore,
            router,
            summarizer,
            Options.Create(new ApifyOptions { WebhookTimeoutSeconds = 300 }),
            new FixedTimeProvider(NowUtc),
            NullLogger<DataServiceResolver>.Instance);

        var selection = ServiceSourceSelection.Create(Nvda, [DataSourceIds.ApifySentiment]);

        // Act
        var result = await resolver.ResolveSelectionAsync(selection, EtDate, Slot, Guid.NewGuid(), "hash1", "worker-1");

        // Assert
        result.Outcome.Should().Be(DataServiceResolveOutcomeKind.AwaitingWebhooks);
        result.PendingWebhookRunIds.Should().ContainSingle().Which.Should().Be("new-run-777");

        await cache.Received(1).ExtendRawLeaseAsync(
            DataSourceIds.ApifySentiment, Nvda, EtDate, Slot, "worker-1", TimeSpan.FromSeconds(300), Arg.Any<CancellationToken>());
        await webhookStore.Received(1).RegisterRunAsync(
            Arg.Is<InFlightWebhookRun>(r => r.RunId == "new-run-777" && r.DefaultDatasetId == "ds-777"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveSelectionAsync_WhenAllSourcesFail_ReturnsAllSourcesFailedWithoutCallingLlm()
    {
        // Arrange
        var cache = Substitute.For<IDistributedDataCache>();
        var webhookStore = Substitute.For<IWebhookRunStore>();
        var summarizer = Substitute.For<IDeepSeekSummarizerClient>();

        var databentoClient = CreateStubClient(DataSourceIds.Databento, usesWebhook: false, TimeSpan.FromHours(12));
        databentoClient.FetchAsync(Arg.Any<DataSourceFetchRequest>(), Arg.Any<CancellationToken>())
            .Returns<DataSourceFetchBatchResult>(_ => throw new HttpRequestException("503 Service Unavailable"));

        var router = new DataRequestRouter([databentoClient]);
        cache.TryAcquireRawGateAsync(DataSourceIds.Databento, Nvda, EtDate, Slot, "worker-1", Arg.Any<TimeSpan>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CacheLeaseOutcome<DataSourceRawPayload>(CacheLeaseOutcomeKind.Acquired, OwnerWorkerId: "worker-1"));

        var resolver = new DataServiceResolver(
            cache,
            webhookStore,
            router,
            summarizer,
            Options.Create(new ApifyOptions()),
            new FixedTimeProvider(NowUtc),
            NullLogger<DataServiceResolver>.Instance);

        var selection = ServiceSourceSelection.Create(Nvda, [DataSourceIds.Databento]);

        // Act
        var result = await resolver.ResolveSelectionAsync(selection, EtDate, Slot, Guid.NewGuid(), "hash1", "worker-1");

        // Assert
        result.Outcome.Should().Be(DataServiceResolveOutcomeKind.AllSourcesFailed);
        await cache.Received(1).MarkRawFailedAsync(
            DataSourceIds.Databento, Nvda, EtDate, Slot, Arg.Any<string>(), TimeSpan.FromSeconds(30),
            Arg.Any<TimeSpan?>(), "worker-1", Arg.Any<CancellationToken>());
        await summarizer.DidNotReceive().SummarizeCombinationAsync(
            Arg.Any<ServiceName>(), Arg.Any<DateOnly>(), Arg.Any<TriggerTimeSlot>(),
            Arg.Any<IReadOnlyList<DataSourceRawPayload>>(), Arg.Any<IReadOnlyList<DataSourceMetadata>>(),
            Arg.Any<IReadOnlyList<string>?>(), Arg.Any<CancellationToken>());
    }

    private static IDataSourceClient CreateStubClient(string sourceId, bool usesWebhook, TimeSpan ttl)
    {
        var client = Substitute.For<IDataSourceClient>();
        client.Metadata.Returns(new DataSourceMetadata(sourceId, $"https://test/{sourceId}", "Read JSON", usesWebhook, ttl));
        client.CanHandleService(Arg.Any<ServiceName>()).Returns(true);
        return client;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
