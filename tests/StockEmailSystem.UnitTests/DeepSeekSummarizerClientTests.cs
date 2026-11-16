using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.NLP;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;

namespace StockEmailSystem.UnitTests;

public sealed class DeepSeekSummarizerClientTests
{
    [Fact]
    public async Task SummarizeCombinationAsync_AppendsOnlySelectedSourcePromptsAfterMasterPrompt()
    {
        // Arrange
        var validContent = """
            {"headline":"NVDA Price Update","summary":"NVDA closed higher on strong volume.","keyTakeaways":["Close $138.35"],"watchItems":["Watch macro rates"],"overallSignal":"BULLISH","sentimentScore":78}
            """;

        var handler = new SequenceHttpMessageHandler(WrapChatCompletion(validContent, "stop"));
        var client = CreateClient(handler);

        var nvda = ServiceName.Create("NVDA_TICKER").Value;
        var etDate = new DateOnly(2026, 11, 15);
        var slot = TriggerTimeSlot.Create("08:00").Value;

        var rawPayloads = new List<DataSourceRawPayload>
        {
            new(
                DataSourceId: DataSourceIds.Databento,
                Service: nvda,
                EtDate: etDate,
                TimeSlot: slot,
                RawJson: "{\"close\":138.35}",
                FetchedAtUtc: DateTimeOffset.UtcNow)
        };

        var selectedMetadata = new List<DataSourceMetadata>
        {
            new(
                DataSourceId: DataSourceIds.Databento,
                EndpointUrl: "https://hist.databento.com/v0/timeseries.get_range",
                LlmSummaryPrompt: "DATABENTO_PROMPT_MARKER",
                UsesWebhook: false,
                CacheTtl: TimeSpan.FromHours(12))
        };

        // Act
        var report = await client.SummarizeCombinationAsync(nvda, etDate, slot, rawPayloads, selectedMetadata);

        // Assert
        report.Headline.Should().Be("NVDA Price Update");
        report.OverallSignal.Should().Be("BULLISH");
        report.SentimentScore.Should().Be(78);

        handler.LastRequestBody.Should().Contain("DATABENTO_PROMPT_MARKER");
        handler.LastRequestBody.Should().NotContain("ApifySentiment");
        handler.LastRequestBody.Should().NotContain("ArbitraryDataClient");
    }

    [Fact]
    public async Task SummarizeCombinationAsync_WhenAllAttemptsTruncated_ReturnsDeterministicFallback()
    {
        // Arrange
        var truncated = "{\"headline\":\"NVDA\",\"summary\":\"Cut off mid sentence";
        var handler = new SequenceHttpMessageHandler(
            WrapChatCompletion(truncated, "length"),
            WrapChatCompletion(truncated, "length"));

        var client = CreateClient(handler);
        var testMock = ServiceName.Create("TEST_MOCK").Value;
        var etDate = new DateOnly(2026, 11, 15);
        var slot = TriggerTimeSlot.Create("08:00").Value;

        var rawPayloads = new List<DataSourceRawPayload>
        {
            new(
                DataSourceId: DataSourceIds.ArbitraryDataClient,
                Service: testMock,
                EtDate: etDate,
                TimeSlot: slot,
                RawJson: "{\"message\":\"SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source\"}",
                FetchedAtUtc: DateTimeOffset.UtcNow,
                ArbitraryData: new ArbitraryDataPayload(
                    DataSourceIds.ArbitraryDataClient,
                    testMock,
                    "SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source",
                    DateTimeOffset.UtcNow))
        };

        var selectedMetadata = new List<DataSourceMetadata>
        {
            new(DataSourceIds.ArbitraryDataClient, "internal://mock", "Read mock JSON.", false, TimeSpan.FromHours(1))
        };

        // Act
        var report = await client.SummarizeCombinationAsync(testMock, etDate, slot, rawPayloads, selectedMetadata);

        // Assert
        handler.CallCount.Should().Be(2);
        report.ModelUsed.Should().Contain("fallback");
        report.Summary.Should().Contain("SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source");
        report.OverallSignal.Should().BeNull();
        report.SentimentScore.Should().BeNull();
    }

    private static DeepSeekSummarizerClient CreateClient(HttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.deepseek.com")
        };

        return new DeepSeekSummarizerClient(
            httpClient,
            Options.Create(new ModelSettings { ModelType = "deepseek-chat", MaxTokens = 800 }),
            Options.Create(new ApiKeysOptions { DeepSeek = "test-key" }),
            NullLogger<DeepSeekSummarizerClient>.Instance);
    }

    private static string WrapChatCompletion(string content, string finishReason) =>
        JsonSerializer.Serialize(new
        {
            id = "chatcmpl-test",
            model = "deepseek-chat",
            choices = new[]
            {
                new
                {
                    index = 0,
                    message = new { role = "assistant", content },
                    finish_reason = finishReason
                }
            }
        });

    private sealed class SequenceHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<string> _responses;

        public SequenceHttpMessageHandler(params string[] responses)
        {
            _responses = new Queue<string>(responses);
        }

        public int CallCount { get; private set; }

        public string? LastRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            var payload = _responses.Count > 1 ? _responses.Dequeue() : _responses.Peek();

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        }
    }
}
