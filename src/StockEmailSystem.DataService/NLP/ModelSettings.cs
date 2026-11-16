namespace StockEmailSystem.DataService.NLP;

/// <summary>
/// Configuration for the LLM model used by DataService.NLPService, bound from the "ModelSettings" config section.
/// </summary>
public sealed class ModelSettings
{
    public const string SectionName = "ModelSettings";

    public string ModelType { get; init; } = "deepseek-chat";

    public string BaseUrl { get; init; } = "https://api.deepseek.com";

    public string ChatCompletionsPath { get; init; } = "/chat/completions";

    public double Temperature { get; init; } = 0.4;

    public int MaxTokens { get; init; } = 2000;
}
