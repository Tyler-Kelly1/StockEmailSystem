using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.Schedules;
using StockEmailSystem.Scheduler.HangfireJobs;
using StockEmailSystem.Scheduler.Orchestration;

namespace StockEmailSystem.UnitTests;

public sealed class RunTimeSlotSchedulesJobTests
{
    [Fact]
    public async Task ExecuteSlotAsync_LoadsJobsForRequestedEtSlotAndTriggersScheduler()
    {
        // Arrange
        var userJobRepository = Substitute.For<IUserJobRepository>();
        var schedulerOrchestrator = Substitute.For<ISchedulerOrchestrator>();
        var slot0800 = TriggerTimeSlot.Create("08:00").Value;

        var uuid = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var job = new UserJob
        {
            Uuid = uuid,
            JobId = jobId,
            TriggerTimeStamp = "08:00",
            User = new User { Uuid = uuid, UserName = "Tyler", Email = "tyler.s.kelly1010@gmail.com" }
        };

        userJobRepository.GetJobsWithSelectionsForSlotAsync(slot0800, Arg.Any<CancellationToken>())
            .Returns([job]);

        schedulerOrchestrator.TriggerUserJobAsync(job, Arg.Any<DateOnly>(), slot0800, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ScheduleExecutionResult(
                Guid.NewGuid(),
                uuid,
                jobId,
                DateTimeOffset.UtcNow,
                new DateOnly(2026, 11, 15),
                slot0800,
                [],
                [],
                [])));

        var fixedTime = new FixedTimeProvider(new DateTimeOffset(2026, 11, 15, 13, 0, 0, TimeSpan.Zero));
        var sut = new RunTimeSlotSchedulesJob(
            userJobRepository,
            schedulerOrchestrator,
            fixedTime,
            NullLogger<RunTimeSlotSchedulesJob>.Instance);

        // Act
        await sut.ExecuteSlotAsync("08:00");

        // Assert
        await schedulerOrchestrator.Received(1).TriggerUserJobAsync(
            job,
            new DateOnly(2026, 11, 15),
            slot0800,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteCurrentEasternSlotAsync_ConvertsUtcToEasternSlot()
    {
        // Arrange: 2026-11-15 13:45 UTC = 08:45 EST -> snaps to 08:30 ET slot
        var userJobRepository = Substitute.For<IUserJobRepository>();
        var schedulerOrchestrator = Substitute.For<ISchedulerOrchestrator>();
        var slot0830 = TriggerTimeSlot.Create("08:30").Value;

        userJobRepository.GetJobsWithSelectionsForSlotAsync(slot0830, Arg.Any<CancellationToken>())
            .Returns([]);

        var fixedTime = new FixedTimeProvider(new DateTimeOffset(2026, 11, 15, 13, 45, 0, TimeSpan.Zero));
        var sut = new RunTimeSlotSchedulesJob(
            userJobRepository,
            schedulerOrchestrator,
            fixedTime,
            NullLogger<RunTimeSlotSchedulesJob>.Instance);

        // Act
        await sut.ExecuteCurrentEasternSlotAsync();

        // Assert
        await userJobRepository.Received(1).GetJobsWithSelectionsForSlotAsync(slot0830, Arg.Any<CancellationToken>());
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
