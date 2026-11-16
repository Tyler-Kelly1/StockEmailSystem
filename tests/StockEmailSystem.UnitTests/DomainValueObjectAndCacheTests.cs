using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.NLP;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;
using StockEmailSystem.Infrastructure.Caching;

namespace StockEmailSystem.UnitTests;

public sealed class DomainValueObjectAndCacheTests
{
    [Fact]
    public void TriggerTimeSlot_AllSlots_Contains48ThirtyMinuteSlots()
    {
        TriggerTimeSlot.AllSlots.Should().HaveCount(48);
        TriggerTimeSlot.AllSlots[0].Value.Should().Be("00:00");
        TriggerTimeSlot.AllSlots[16].Value.Should().Be("08:00");
        TriggerTimeSlot.AllSlots[17].Value.Should().Be("08:30");
        TriggerTimeSlot.AllSlots[^1].Value.Should().Be("23:30");
    }

    [Theory]
    [InlineData("08:00", true)]
    [InlineData("8:30", true)]
    [InlineData("23:30", true)]
    [InlineData("08:15", false)]
    [InlineData("24:00", false)]
    [InlineData("", false)]
    public void TriggerTimeSlot_Create_ValidatesThirtyMinuteIncrements(string raw, bool expectedSuccess)
    {
        var result = TriggerTimeSlot.Create(raw);
        result.IsSuccess.Should().Be(expectedSuccess);
    }

    [Fact]
    public void ServiceName_Create_ValidatesFormatAndExtractsTicker()
    {
        var nvda = ServiceName.Create("nvda_ticker");
        nvda.IsSuccess.Should().BeTrue();
        nvda.Value.Value.Should().Be("NVDA_TICKER");
        nvda.Value.TryExtractTicker(out var ticker).Should().BeTrue();
        ticker.Value.Should().Be("NVDA");

        var mock = ServiceName.Create("TEST_MOCK");
        mock.IsSuccess.Should().BeTrue();
        mock.Value.TryExtractTicker(out _).Should().BeFalse();

        ServiceName.Create("BAD").IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task InMemoryDataSourceCache_MatchesCanonicalOrderAndIsolatesByTimeSlot()
    {
        // Arrange
        var fakeTime = new MutableFakeTimeProvider(new DateTimeOffset(2026, 11, 15, 13, 0, 0, TimeSpan.Zero));
        var promptProvider = new ConfigPromptVersionProvider(
            Options.Create(new DataSourcesOptions()),
            Options.Create(new ModelSettings()));
        var cache = new InMemoryDataSourceCache(
            promptProvider,
            fakeTime,
            NullLogger<InMemoryDataSourceCache>.Instance);

        var nvda = ServiceName.Create("NVDA_TICKER").Value;
        var etDate = new DateOnly(2026, 11, 15);
        var slot0800 = TriggerTimeSlot.Create("08:00").Value;
        var slot0830 = TriggerTimeSlot.Create("08:30").Value;

        var canonicalOrder = ServiceSourceSelection.Create(nvda, [DataSourceIds.Databento, DataSourceIds.ApifySentiment]);
        var reversedOrder = ServiceSourceSelection.Create(nvda, [DataSourceIds.ApifySentiment, DataSourceIds.Databento]);

        var promptHash = promptProvider.ComputeCombinationPromptHash(canonicalOrder.CanonicalDataSources);
        var report = new ServiceCombinationReport(
            Service: nvda,
            CanonicalDataSources: canonicalOrder.CanonicalDataSources,
            EtDate: etDate,
            TimeSlot: slot0800,
            PromptHash: promptHash,
            Analysis: new ModularLlmReport("Headline", "Summary", ["Takeaway"], ["Watch"], "BULLISH", 80, "deepseek-chat"),
            RawPayloads: [],
            GeneratedAtUtc: fakeTime.GetUtcNow());

        await cache.SetCombinationReportAsync(report, TimeSpan.FromHours(2));

        // Act & Assert: reversed source input order hits same canonical key for 08:00, misses for 08:30
        var hitPartition = await cache.PartitionServiceRequestsAsync(etDate, slot0800, [reversedOrder]);
        hitPartition.CachedSelections.Should().ContainSingle();
        hitPartition.MissingSelections.Should().BeEmpty();

        var differentSlotPartition = await cache.PartitionServiceRequestsAsync(etDate, slot0830, [canonicalOrder]);
        differentSlotPartition.CachedSelections.Should().BeEmpty();
        differentSlotPartition.MissingSelections.Should().ContainSingle();

        // Advance time past 2-hour TTL -> expires
        fakeTime.Advance(TimeSpan.FromHours(3));
        var expiredPartition = await cache.PartitionServiceRequestsAsync(etDate, slot0800, [canonicalOrder]);
        expiredPartition.CachedSelections.Should().BeEmpty();
        expiredPartition.MissingSelections.Should().ContainSingle();
    }

    private sealed class MutableFakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public MutableFakeTimeProvider(DateTimeOffset initialUtc) => _utcNow = initialUtc;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }
}
