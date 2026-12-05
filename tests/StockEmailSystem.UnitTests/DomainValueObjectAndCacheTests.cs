using FluentAssertions;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.NLP;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Schedules;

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
    public void ServiceSourceSelection_Create_CanonicalizesAndSortsSourcesDeterministically()
    {
        var nvda = ServiceName.Create("NVDA_TICKER").Value;
        var a = ServiceSourceSelection.Create(nvda, ["databento", "apifysentiment", "Databento"]);
        var b = ServiceSourceSelection.Create(nvda, ["ApifySentiment", "Databento"]);

        a.CanonicalSourcesKey.Should().Be("ApifySentiment,Databento");
        a.CanonicalSourcesKey.Should().Be(b.CanonicalSourcesKey);

        var promptProvider = new ConfigPromptVersionProvider(
            Options.Create(new DataSourcesOptions()),
            Options.Create(new ModelSettings()));

        var hashA = promptProvider.ComputeCombinationPromptHash(a.CanonicalDataSources);
        var hashB = promptProvider.ComputeCombinationPromptHash(b.CanonicalDataSources);
        hashA.Should().Be(hashB).And.NotBeNullOrWhiteSpace();
    }
}
