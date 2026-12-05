using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;

namespace StockEmailSystem.DataService.NLP;

/// <summary>
/// HTTP client for the DeepSeek Chat Completions API inside DataService.NLPService.
/// Combines the Master Financial Analyst Prompt with ONLY the selected data sources' injected prompts.
/// </summary>
public sealed class DeepSeekSummarizerClient : IDeepSeekSummarizerClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly ModelSettings _modelSettings;
    private readonly ApiKeysOptions _apiKeys;
    private readonly ILogger<DeepSeekSummarizerClient> _logger;

    public DeepSeekSummarizerClient(
        HttpClient httpClient,
        IOptions<ModelSettings> modelSettings,
        IOptions<ApiKeysOptions> apiKeys,
        ILogger<DeepSeekSummarizerClient> logger)
    {
        _httpClient = httpClient;
        _modelSettings = modelSettings.Value;
        _apiKeys = apiKeys.Value;
        _logger = logger;
    }

    public Task<ModularLlmReport> SummarizeCombinationAsync(
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<DataSourceRawPayload> rawPayloads,
        IReadOnlyList<DataSourceMetadata> selectedSourceMetadata,
        CancellationToken cancellationToken = default) =>
        SummarizeCombinationAsync(
            service,
            etDate,
            timeSlot,
            rawPayloads,
            selectedSourceMetadata,
            unavailableSources: null,
            cancellationToken);

    public async Task<ModularLlmReport> SummarizeCombinationAsync(
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<DataSourceRawPayload> rawPayloads,
        IReadOnlyList<DataSourceMetadata> selectedSourceMetadata,
        IReadOnlyList<string>? unavailableSources,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_apiKeys.DeepSeek))
        {
            throw new InvalidOperationException(
                "DeepSeek API key is not configured under 'ApiKeys:DeepSeek' in appsettings.");
        }

        if (string.IsNullOrWhiteSpace(_modelSettings.ModelType))
        {
            throw new InvalidOperationException(
                "LLM model type is not configured under 'ModelSettings:ModelType' in appsettings.");
        }

        var systemPrompt = LlmMasterPrompts.BuildSystemPrompt(selectedSourceMetadata);

        var sourceEnvelope = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var payload in rawPayloads.OrderBy(p => p.DataSourceId, StringComparer.OrdinalIgnoreCase))
        {
            using var doc = JsonDocument.Parse(payload.RawJson);
            sourceEnvelope[payload.DataSourceId] = doc.RootElement.Clone();
        }

        var userPayloadJson = unavailableSources is { Count: > 0 }
            ? JsonSerializer.Serialize(new
            {
                service = service.Value,
                etDate = etDate.ToString("yyyy-MM-dd"),
                etTimeSlot = timeSlot.Value,
                selectedSources = selectedSourceMetadata.Select(m => m.DataSourceId).OrderBy(s => s, StringComparer.OrdinalIgnoreCase),
                unavailableSources = unavailableSources.OrderBy(s => s, StringComparer.OrdinalIgnoreCase),
                payloads = sourceEnvelope
            })
            : JsonSerializer.Serialize(new
            {
                service = service.Value,
                etDate = etDate.ToString("yyyy-MM-dd"),
                etTimeSlot = timeSlot.Value,
                selectedSources = selectedSourceMetadata.Select(m => m.DataSourceId).OrderBy(s => s, StringComparer.OrdinalIgnoreCase),
                payloads = sourceEnvelope
            });

        var degradedGuidance = unavailableSources is { Count: > 0 }
            ? $"\nNote: The following selected data source(s) were temporarily unavailable and must NOT be fabricated: {string.Join(", ", unavailableSources)}."
            : string.Empty;

        const int maxAttempts = 2;
        var baseMaxTokens = Math.Max(_modelSettings.MaxTokens, 2000);

        for (var attempt = 1; ; attempt++)
        {
            var requestMaxTokens = attempt == 1 ? baseMaxTokens : Math.Max(baseMaxTokens * 2, 4000);
            var chatRequest = new DeepSeekChatRequest(
                Model: _modelSettings.ModelType,
                Messages:
                [
                    new DeepSeekMessage("system", systemPrompt),
                    new DeepSeekMessage("user", $"Analyze this service combination payload and return compact valid JSON:{degradedGuidance}\n{userPayloadJson}")
                ],
                Temperature: _modelSettings.Temperature,
                MaxTokens: requestMaxTokens,
                ResponseFormat: new DeepSeekResponseFormat("json_object"));

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, _modelSettings.ChatCompletionsPath)
            {
                Content = JsonContent.Create(chatRequest, options: JsonOptions)
            };
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKeys.DeepSeek);

            _logger.LogInformation(
                "[DataService.NLPService] Calling DeepSeek ({ModelType}) for {Service} [{Sources}] @ {Date} {Slot} ET (attempt {Attempt}/{MaxAttempts})...",
                _modelSettings.ModelType,
                service.Value,
                string.Join(",", selectedSourceMetadata.Select(m => m.DataSourceId)),
                etDate.ToString("yyyy-MM-dd"),
                timeSlot.Value,
                attempt,
                maxAttempts);

            using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogError(
                    "DeepSeek API request failed for {Service} with status {StatusCode}: {ErrorBody}",
                    service.Value,
                    (int)response.StatusCode,
                    errorBody);
                response.EnsureSuccessStatusCode();
            }

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            var chatResponse = JsonSerializer.Deserialize<DeepSeekChatResponse>(responseBody, JsonOptions);
            var choice = chatResponse?.Choices?.FirstOrDefault();
            var rawContent = choice?.Message?.Content;
            var finishReason = choice?.FinishReason;
            var modelUsed = string.IsNullOrWhiteSpace(chatResponse?.Model)
                ? _modelSettings.ModelType
                : chatResponse.Model;

            if (string.IsNullOrWhiteSpace(rawContent))
            {
                _logger.LogWarning(
                    "DeepSeek returned an empty completion for {Service} (finish_reason={FinishReason}).",
                    service.Value,
                    finishReason ?? "null");

                if (attempt < maxAttempts)
                {
                    continue;
                }

                return BuildDeterministicFallback(service, rawPayloads, $"{modelUsed} (fallback)");
            }

            var cleanedJson = ExtractJsonObject(StripMarkdownCodeFences(rawContent));
            try
            {
                var parsed = JsonSerializer.Deserialize<DeepSeekModularAnalysisOutput>(cleanedJson, JsonOptions);
                if (parsed is not null)
                {
                    var normalizedSignal = NormalizeOptionalSignal(parsed.OverallSignal);
                    int? normalizedScore = parsed.SentimentScore.HasValue
                        ? Math.Clamp(parsed.SentimentScore.Value, 0, 100)
                        : null;

                    return new ModularLlmReport(
                        Headline: string.IsNullOrWhiteSpace(parsed.Headline) ? $"{service.Value} Digest Update" : parsed.Headline.Trim(),
                        Summary: string.IsNullOrWhiteSpace(parsed.Summary) ? "Market intelligence summary generated." : parsed.Summary.Trim(),
                        KeyTakeaways: parsed.KeyTakeaways ?? [],
                        WatchItems: parsed.WatchItems ?? [],
                        OverallSignal: normalizedSignal,
                        SentimentScore: normalizedScore,
                        ModelUsed: modelUsed);
                }
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(
                    ex,
                    "DeepSeek returned malformed JSON for {Service} on attempt {Attempt}/{MaxAttempts}. Raw content: {RawContent}",
                    service.Value,
                    attempt,
                    maxAttempts,
                    rawContent);

                if (attempt < maxAttempts)
                {
                    continue;
                }

                return BuildDeterministicFallback(service, rawPayloads, $"{modelUsed} (fallback)");
            }

            if (attempt >= maxAttempts)
            {
                return BuildDeterministicFallback(service, rawPayloads, $"{modelUsed} (fallback)");
            }
        }
    }

    private static ModularLlmReport BuildDeterministicFallback(
        ServiceName service,
        IReadOnlyList<DataSourceRawPayload> rawPayloads,
        string modelUsed)
    {
        var summaryParts = new List<string>();
        var takeaways = new List<string>();
        var watchItems = new List<string>();

        var price = rawPayloads.FirstOrDefault(p => p.PriceSnapshot is not null)?.PriceSnapshot;
        var sentiment = rawPayloads.FirstOrDefault(p => p.Sentiment is not null)?.Sentiment;
        var arbitrary = rawPayloads.FirstOrDefault(p => p.ArbitraryData is not null)?.ArbitraryData;

        if (price is not null)
        {
            var changeClause = price.DailyChangePercent.HasValue
                ? $" ({price.DailyChangePercent.Value:+0.00;-0.00;0.00}%)"
                : string.Empty;
            summaryParts.Add($"Closed at ${price.Close:F2}{changeClause} on volume of {price.Volume:N0}.");
            takeaways.Add($"Latest close ${price.Close:F2} (range ${price.Low:F2} - ${price.High:F2})");
        }

        if (sentiment is not null)
        {
            summaryParts.Add($"Social sentiment on {sentiment.Source} is {sentiment.SentimentSignal} at rank #{sentiment.Rank} with {sentiment.Mentions24h:N0} mentions.");
            takeaways.Add($"{sentiment.Mentions24h:N0} 24h mentions ({sentiment.Upvotes24h:N0} upvotes)");
        }

        if (arbitrary is not null)
        {
            summaryParts.Add($"Mock data feed reports: \"{arbitrary.Message}\".");
            watchItems.Add("Verified test mock pipeline source payload.");
        }

        if (summaryParts.Count == 0)
        {
            summaryParts.Add($"Processed {rawPayloads.Count} selected data source(s) for {service.Value}.");
        }

        var signal = sentiment is not null
            ? NormalizeOptionalSignal(sentiment.SentimentSignal)
            : price?.DailyChangePercent switch
            {
                > 0 => "BULLISH",
                < 0 => "BEARISH",
                not null => "NEUTRAL",
                _ => null
            };

        int? score = signal switch
        {
            "BULLISH" => 70,
            "BEARISH" => 35,
            "NEUTRAL" => 55,
            _ => null
        };

        return new ModularLlmReport(
            Headline: $"{service.Value} Summary Update",
            Summary: string.Join(" ", summaryParts),
            KeyTakeaways: takeaways,
            WatchItems: watchItems,
            OverallSignal: signal,
            SentimentScore: score,
            ModelUsed: modelUsed);
    }

    private static string ExtractJsonObject(string content)
    {
        var firstBrace = content.IndexOf('{');
        var lastBrace = content.LastIndexOf('}');
        if (firstBrace >= 0 && lastBrace > firstBrace)
        {
            return content[firstBrace..(lastBrace + 1)];
        }

        return content;
    }

    private static string StripMarkdownCodeFences(string content)
    {
        var trimmed = content.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            return trimmed;
        }

        var firstNewLine = trimmed.IndexOf('\n');
        var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
        if (firstNewLine >= 0 && lastFence > firstNewLine)
        {
            return trimmed[(firstNewLine + 1)..lastFence].Trim();
        }

        return trimmed;
    }

    private static string? NormalizeOptionalSignal(string? signal)
    {
        if (string.IsNullOrWhiteSpace(signal))
        {
            return null;
        }

        return signal.Trim().ToUpperInvariant() switch
        {
            "BULLISH" => "BULLISH",
            "BEARISH" => "BEARISH",
            "NEUTRAL" => "NEUTRAL",
            _ => null
        };
    }
}
