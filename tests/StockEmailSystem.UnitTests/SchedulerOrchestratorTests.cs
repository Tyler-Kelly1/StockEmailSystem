using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.Schedules;
using StockEmailSystem.Scheduler.Orchestration;

namespace StockEmailSystem.UnitTests;

public sealed class SchedulerOrchestratorTests
{
    private readonly IDataSourceCache _dataSourceCache = Substitute.For<IDataSourceCache>();
    private readonly IDataBuilderOrchestrator _dataBuilderOrchestrator = Substitute.For<IDataBuilderOrchestrator>();
    private readonly IDataServiceOrchestrator _dataServiceOrchestrator = Substitute.For<IDataServiceOrchestrator>();
    private readonly SchedulerOrchestrator _sut;

    public SchedulerOrchestratorTests()
    {
        _sut = new SchedulerOrchestrator(
            _dataSourceCache,
            _dataBuilderOrchestrator,
            _dataServiceOrchestrator,
            TimeProvider.System,
            NullLogger<SchedulerOrchestrator>.Instance);
    }

    [Fact]
    public async Task TriggerUserJobAsync_WhenAllCombinationsCached_RoutesToDataBuilderAndSkipsDataService()
    {
        // Arrange
        var job = BuildSampleUserJob();
        var etDate = new DateOnly(2026, 11, 15);
        var slot = TriggerTimeSlot.Create("08:00").Value;
        var nvdaSel = ServiceSourceSelection.Create(ServiceName.Create("NVDA_TICKER").Value, [DataSourceIds.Databento]);

        _dataSourceCache
            .PartitionServiceRequestsAsync(etDate, slot, Arg.Any<IReadOnlyList<ServiceSourceSelection>>(), Arg.Any<CancellationToken>())
            .Returns(new DataSourceCachePartitionResult(
                CachedSelections: [nvdaSel],
                MissingSelections: []));

        // Act
        var result = await _sut.TriggerUserJobAsync(job, etDate, slot);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.FirstPathCachedSelections.Should().ContainSingle();
        result.Value.SecondPathDispatchedSelections.Should().BeEmpty();

        await _dataBuilderOrchestrator.Received(1).InitializeScheduleAsync(
            Arg.Is<ScheduleExecutionResult>(r => r.CorrelationId == result.Value.CorrelationId),
            Arg.Any<CancellationToken>());

        await _dataServiceOrchestrator.DidNotReceiveWithAnyArgs().EnqueueMissingRequestsAsync(
            default, default, default, default!, default);
    }

    [Fact]
    public async Task TriggerUserJobAsync_WhenCacheMiss_DispatchesMissingToDataService()
    {
        // Arrange
        var job = BuildSampleUserJob();
        var etDate = new DateOnly(2026, 11, 15);
        var slot = TriggerTimeSlot.Create("08:00").Value;
        var nvdaSel = ServiceSourceSelection.Create(ServiceName.Create("NVDA_TICKER").Value, [DataSourceIds.Databento]);

        _dataSourceCache
            .PartitionServiceRequestsAsync(etDate, slot, Arg.Any<IReadOnlyList<ServiceSourceSelection>>(), Arg.Any<CancellationToken>())
            .Returns(new DataSourceCachePartitionResult(
                CachedSelections: [],
                MissingSelections: [nvdaSel]));

        // Act
        var result = await _sut.TriggerUserJobAsync(job, etDate, slot);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _dataServiceOrchestrator.Received(1).EnqueueMissingRequestsAsync(
            result.Value.CorrelationId,
            etDate,
            slot,
            Arg.Is<IReadOnlyList<ServiceSourceSelection>>(l => l.Count == 1),
            Arg.Any<CancellationToken>());
    }

    private static UserJob BuildSampleUserJob()
    {
        var uuid = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        return new UserJob
        {
            Uuid = uuid,
            JobId = jobId,
            TriggerTimeStamp = "08:00",
            User = new User { Uuid = uuid, UserName = "Tyler", Email = "tyler.s.kelly1010@gmail.com" },
            SelectedServices =
            [
                new UserSelectedService
                {
                    Uuid = uuid,
                    JobId = jobId,
                    Service = "NVDA_TICKER",
                    SelectedSources =
                    [
                        new UserSelectedSource { Uuid = uuid, JobId = jobId, Service = "NVDA_TICKER", DataSource = DataSourceIds.Databento }
                    ]
                }
            ]
        };
    }
}
