using System.Text.Json.Serialization;

namespace StockEmailSystem.DataService.NLP;

public sealed record DeepSeekChatRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("messages")] IReadOnlyList<DeepSeekMessage> Messages,
    [property: JsonPropertyName("temperature")] double Temperature,
    [property: JsonPropertyName("max_tokens")] int MaxTokens,
    [property: JsonPropertyName("response_format")] DeepSeekResponseFormat ResponseFormat);

public sealed record DeepSeekMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content);

public sealed record DeepSeekResponseFormat(
    [property: JsonPropertyName("type")] string Type);

public sealed record DeepSeekChatResponse(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("model")] string? Model,
    [property: JsonPropertyName("choices")] IReadOnlyList<DeepSeekChoice>? Choices);

public sealed record DeepSeekChoice(
    [property: JsonPropertyName("index")] int Index,
    [property: JsonPropertyName("message")] DeepSeekMessage? Message,
    [property: JsonPropertyName("finish_reason")] string? FinishReason = null);

public sealed record DeepSeekModularAnalysisOutput(
    [property: JsonPropertyName("headline")] string? Headline,
    [property: JsonPropertyName("summary")] string? Summary,
    [property: JsonPropertyName("keyTakeaways")] IReadOnlyList<string>? KeyTakeaways,
    [property: JsonPropertyName("watchItems")] IReadOnlyList<string>? WatchItems,
    [property: JsonPropertyName("overallSignal")] string? OverallSignal,
    [property: JsonPropertyName("sentimentScore")] int? SentimentScore);
