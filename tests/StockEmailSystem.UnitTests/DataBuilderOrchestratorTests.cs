using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StockEmailSystem.DataBuilder.Aggregation;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Email;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.UnitTests;

public sealed class DataBuilderOrchestratorTests
{
    private readonly IDataSourceCache _dataSourceCache = Substitute.For<IDataSourceCache>();
    private readonly IEmailFactoryOrchestrator _emailFactoryOrchestrator = Substitute.For<IEmailFactoryOrchestrator>();
    private readonly DigestExecutionStore _executionStore = new();
    private readonly DataBuilderOrchestrator _sut;

    public DataBuilderOrchestratorTests()
    {
        _sut = new DataBuilderOrchestrator(
            _dataSourceCache,
            _executionStore,
            _emailFactoryOrchestrator,
            TimeProvider.System,
            NullLogger<DataBuilderOrchestrator>.Instance);
    }

    [Fact]
    public async Task InitializeAndSignal_CombinesFirstPathCacheHitAndSignaledSecondPathFromCache()
    {
        // Arrange
        var correlationId = Guid.NewGuid();
        var etDate = new DateOnly(2026, 11, 15);
        var slot = TriggerTimeSlot.Create("08:00").Value;

        var msft = ServiceName.Create("MSFT_TICKER").Value;
        var testMock = ServiceName.Create("TEST_MOCK").Value;
        var msftSel = ServiceSourceSelection.Create(msft, [DataSourceIds.Databento]);
        var mockSel = ServiceSourceSelection.Create(testMock, [DataSourceIds.ArbitraryDataClient]);

        var msftReport = new ServiceCombinationReport(
            msft, [DataSourceIds.Databento], etDate, slot, "hash1",
            new ModularLlmReport("MSFT Price", "Closed higher.", ["Up 2%"], [], "BULLISH", 75, "deepseek-chat"),
            [], DateTimeOffset.UtcNow);

        var mockReport = new ServiceCombinationReport(
            testMock, [DataSourceIds.ArbitraryDataClient], etDate, slot, "hash2",
            new ModularLlmReport("Mock Test", "Test alert.", ["Verified"], [], null, null, "deepseek-chat"),
            [], DateTimeOffset.UtcNow);

        _dataSourceCache.GetCombinationReportsAsync(etDate, slot, Arg.Is<IReadOnlyList<ServiceSourceSelection>>(l => l.Count == 1 && l[0].Service == msft), Arg.Any<CancellationToken>())
            .Returns([msftReport]);
        _dataSourceCache.GetCombinationReportsAsync(etDate, slot, Arg.Is<IReadOnlyList<ServiceSourceSelection>>(l => l.Count == 1 && l[0].Service == testMock), Arg.Any<CancellationToken>())
            .Returns([mockReport]);

        var scheduleResult = new ScheduleExecutionResult(
            CorrelationId: correlationId,
            UserUuid: Guid.NewGuid(),
            JobId: Guid.NewGuid(),
            TriggeredAtUtc: DateTimeOffset.UtcNow,
            EtDate: etDate,
            TimeSlot: slot,
            RequestedSelections: [msftSel, mockSel],
            FirstPathCachedSelections: [msftSel],
            SecondPathDispatchedSelections: [mockSel],
            RecipientUserName: "Tyler",
            RecipientEmail: "tyler.s.kelly1010@gmail.com");

        // Act 1: Path 1st pulls MSFT from cache, awaits TEST_MOCK
        await _sut.InitializeScheduleAsync(scheduleResult);

        _executionStore.GetSnapshot(correlationId)!.Status.Should().Be(DigestExecutionStatus.AwaitingSecondPath);
        await _emailFactoryOrchestrator.DidNotReceiveWithAnyArgs().SendDigestAsync(default!, default);

        // Act 2: DataService signals TEST_MOCK ready in cache -> DataBuilder reads from cache and dispatches
        await _sut.NotifySecondPathReadyAsync(correlationId, [mockSel]);

        _executionStore.GetSnapshot(correlationId)!.Status.Should().Be(DigestExecutionStatus.Completed);
        await _emailFactoryOrchestrator.Received(1).SendDigestAsync(
            Arg.Is<DigestEmailPayload>(p =>
                p.CorrelationId == correlationId &&
                p.ServiceBlocks.Count == 2 &&
                p.ServiceBlocks[0].Service == msft &&
                p.ServiceBlocks[1].Service == testMock),
            Arg.Any<CancellationToken>());
    }
}
