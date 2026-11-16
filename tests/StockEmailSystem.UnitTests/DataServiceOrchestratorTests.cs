using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.Clients.Arbitrary;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.DataRequestSystem;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.DataService.NLP;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;
using StockEmailSystem.Infrastructure.Caching;

namespace StockEmailSystem.UnitTests;

public sealed class DataServiceOrchestratorTests
{
    [Fact]
    public async Task EnqueueMissingRequestsAsync_WhenSyncOnlyMock_WritesRawAndReportAndSignalsDataBuilder()
    {
        // Arrange
        var dataSourcesOptions = Options.Create(new DataSourcesOptions());
        var modelSettings = Options.Create(new ModelSettings());
        var promptProvider = new ConfigPromptVersionProvider(dataSourcesOptions, modelSettings);
        var cache = new InMemoryDataSourceCache(promptProvider, TimeProvider.System, NullLogger<InMemoryDataSourceCache>.Instance);

        var arbitraryClient = new ArbitraryDataClient(
            dataSourcesOptions,
            TimeProvider.System,
            NullLogger<ArbitraryDataClient>.Instance);
        var router = new DataRequestRouter([arbitraryClient]);

        var summarizer = Substitute.For<IDeepSeekSummarizerClient>();
        summarizer.SummarizeCombinationAsync(
                Arg.Any<ServiceName>(),
                Arg.Any<DateOnly>(),
                Arg.Any<TriggerTimeSlot>(),
                Arg.Any<IReadOnlyList<DataSourceRawPayload>>(),
                Arg.Any<IReadOnlyList<DataSourceMetadata>>(),
                Arg.Any<CancellationToken>())
            .Returns(new ModularLlmReport(
                "Mock Test Alert",
                "Test source message processed.",
                ["Mock worked"],
                [],
                null,
                null,
                "deepseek-chat"));

        var dataBuilder = Substitute.For<IDataBuilderOrchestrator>();
        var apifyClient = Substitute.For<IApifyClient>();
        var runStore = new ApifyInFlightRunStore(TimeProvider.System, NullLogger<ApifyInFlightRunStore>.Instance);

        var sut = new DataServiceOrchestrator(
            router,
            apifyClient,
            runStore,
            summarizer,
            cache,
            promptProvider,
            TimeProvider.System,
            NullLogger<DataServiceOrchestrator>.Instance,
            dataBuilder);

        var correlationId = Guid.NewGuid();
        var etDate = new DateOnly(2026, 11, 15);
        var slot = TriggerTimeSlot.Create("08:00").Value;
        var testMock = ServiceName.Create("TEST_MOCK").Value;
        var selection = ServiceSourceSelection.Create(testMock, [DataSourceIds.ArbitraryDataClient]);

        // Act
        await sut.EnqueueMissingRequestsAsync(correlationId, etDate, slot, [selection]);

        // Assert: raw cache + combination report cache + completion signal to DataBuilder
        var raw = await cache.GetRawPayloadsAsync(etDate, slot, DataSourceIds.ArbitraryDataClient, [testMock]);
        raw.Should().ContainKey(testMock);
        raw[testMock].RawJson.Should().Contain(ArbitraryDataClient.MockMessage);

        var reports = await cache.GetCombinationReportsAsync(etDate, slot, [selection]);
        reports.Should().ContainSingle();
        reports[0].Analysis.Headline.Should().Be("Mock Test Alert");

        await dataBuilder.Received(1).NotifySecondPathReadyAsync(
            correlationId,
            Arg.Is<IReadOnlyList<ServiceSourceSelection>>(l => l.Count == 1 && l[0].Service == testMock),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EnqueueAndWebhook_WhenApifyWebhookCompletes_ReusesRawAndSignalsDataBuilder()
    {
        // Arrange
        var dataSourcesOptions = Options.Create(new DataSourcesOptions());
        var modelSettings = Options.Create(new ModelSettings());
        var promptProvider = new ConfigPromptVersionProvider(dataSourcesOptions, modelSettings);
        var cache = new InMemoryDataSourceCache(promptProvider, TimeProvider.System, NullLogger<InMemoryDataSourceCache>.Instance);

        var nvda = ServiceName.Create("NVDA_TICKER").Value;
        var nvdaTicker = TickerSymbol.Create("NVDA").Value;
        var etDate = new DateOnly(2026, 11, 15);
        var slot = TriggerTimeSlot.Create("08:00").Value;
        var correlationId = Guid.NewGuid();

        var databentoClient = Substitute.For<IDataSourceClient>();
        databentoClient.Metadata.Returns(new DataSourceMetadata(
            DataSourceIds.Databento, "https://hist.databento.com", "Read Databento", false, TimeSpan.FromHours(12)));
        databentoClient.CanHandleService(nvda).Returns(true);
        databentoClient.FetchAsync(Arg.Any<DataSourceFetchRequest>(), Arg.Any<CancellationToken>())
            .Returns(new DataSourceFetchBatchResult(new Dictionary<ServiceName, DataSourceRawPayload>
            {
                [nvda] = new DataSourceRawPayload(
                    DataSourceIds.Databento,
                    nvda,
                    etDate,
                    slot,
                    "{\"close\":138.35}",
                    DateTimeOffset.UtcNow,
                    PriceSnapshot: new StockPriceSnapshot(nvdaTicker, DateTimeOffset.UtcNow, 136m, 139m, 135m, 138.35m, 135m, 2.48m, 1_500_000L))
            }));

        var apifyDataSourceClient = Substitute.For<IDataSourceClient>();
        apifyDataSourceClient.Metadata.Returns(new DataSourceMetadata(
            DataSourceIds.ApifySentiment, "https://api.apify.com", "Read Apify", true, TimeSpan.FromHours(3)));
        apifyDataSourceClient.CanHandleService(nvda).Returns(true);
        apifyDataSourceClient.FetchAsync(Arg.Any<DataSourceFetchRequest>(), Arg.Any<CancellationToken>())
            .Returns(new DataSourceFetchBatchResult(
                new Dictionary<ServiceName, DataSourceRawPayload>(),
                PendingWebhookRunId: "run_v2_1",
                PendingDefaultDatasetId: "ds_v2_1"));

        var apifyClient = Substitute.For<IApifyClient>();
        apifyClient.GetDatasetItemsAsync("ds_v2_1", Arg.Any<CancellationToken>())
            .Returns(new Dictionary<TickerSymbol, SentimentPayload>
            {
                [nvdaTicker] = new SentimentPayload(nvdaTicker, "NVIDIA", 1, 400, 2500, 1, 300, 33.3m, 0, 6.25m, "BULLISH", "all-stocks", DateTimeOffset.UtcNow)
            });

        var router = new DataRequestRouter([databentoClient, apifyDataSourceClient]);
        var summarizer = Substitute.For<IDeepSeekSummarizerClient>();
        summarizer.SummarizeCombinationAsync(
                Arg.Any<ServiceName>(),
                Arg.Any<DateOnly>(),
                Arg.Any<TriggerTimeSlot>(),
                Arg.Any<IReadOnlyList<DataSourceRawPayload>>(),
                Arg.Any<IReadOnlyList<DataSourceMetadata>>(),
                Arg.Any<CancellationToken>())
            .Returns(new ModularLlmReport("NVDA Combined", "Bullish price + sentiment.", ["Strong"], ["None"], "BULLISH", 85, "deepseek-chat"));

        var dataBuilder = Substitute.For<IDataBuilderOrchestrator>();
        var runStore = new ApifyInFlightRunStore(TimeProvider.System, NullLogger<ApifyInFlightRunStore>.Instance);

        var sut = new DataServiceOrchestrator(
            router,
            apifyClient,
            runStore,
            summarizer,
            cache,
            promptProvider,
            TimeProvider.System,
            NullLogger<DataServiceOrchestrator>.Instance,
            dataBuilder);

        var selection = ServiceSourceSelection.Create(nvda, [DataSourceIds.Databento, DataSourceIds.ApifySentiment]);

        // Act 1: Enqueue awaits webhook
        await sut.EnqueueMissingRequestsAsync(correlationId, etDate, slot, [selection]);
        await dataBuilder.DidNotReceiveWithAnyArgs().NotifySecondPathReadyAsync(default, default!, default);

        // Act 2: Webhook completes
        var webhookResult = await sut.HandleWebhookAsync(new ApifyWebhookPayload(
            RunId: "run_v2_1",
            CorrelationId: correlationId,
            DefaultDatasetId: "ds_v2_1",
            Status: "SUCCEEDED"));

        // Assert
        webhookResult.Matched.Should().BeTrue();
        webhookResult.CorrelatedServiceCount.Should().Be(1);

        var reports = await cache.GetCombinationReportsAsync(etDate, slot, [selection]);
        reports.Should().ContainSingle();
        reports[0].RawPayloads.Should().HaveCount(2);

        await dataBuilder.Received(1).NotifySecondPathReadyAsync(
            correlationId,
            Arg.Is<IReadOnlyList<ServiceSourceSelection>>(l => l.Count == 1),
            Arg.Any<CancellationToken>());
    }
}
