using System.Text;
using StockEmailSystem.Domain.DataSources;

namespace StockEmailSystem.DataService.NLP;

/// <summary>
/// Holds the Master Financial Analyst Prompt inside DataService.NLPService and dynamically
/// appends only the selected data sources' appsettings-injected payload-reading prompts.
/// </summary>
public static class LlmMasterPrompts
{
    public const string MasterFinancialAnalystPrompt = """
        You are a financial market analyst generating concise, high-signal digest insights for investors.
        Always write in a professional, optimistic tone: highlight constructive opportunities, momentum, and forward-looking takeaways while remaining honest, grounded, and accurate to the provided JSON payloads.

        You will receive a service identifier and raw JSON payloads ONLY for the data sources selected by the user.
        Follow the data-reading instructions provided below for each included source, synthesize all included sources together using full context, and do not invent metrics from unselected sources.

        Respond ONLY with a valid JSON object matching this exact schema:
        {
          "headline": "Short, engaging single-line headline",
          "summary": "2-4 sentences synthesizing the included data sources in a professional, optimistic tone.",
          "keyTakeaways": ["Key takeaway 1", "Key takeaway 2"],
          "watchItems": ["Measured risk or watch item 1"],
          "overallSignal": "BULLISH | BEARISH | NEUTRAL | null",
          "sentimentScore": 75
        }
        Rules for optional fields:
        - Include "overallSignal" ("BULLISH", "BEARISH", or "NEUTRAL") and "sentimentScore" (integer 0 to 100) when market price or sentiment data is present.
        - Set "overallSignal" and "sentimentScore" to null when directional market sentiment is not applicable (e.g., pure mock/test feeds or non-directional briefings).
        """;

    public static string BuildSystemPrompt(IReadOnlyList<DataSourceMetadata> selectedSourceMetadata)
    {
        var sb = new StringBuilder(MasterFinancialAnalystPrompt.Trim());

        if (selectedSourceMetadata.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine();
            sb.AppendLine("Selected Data Source Payload Reading Instructions:");
            foreach (var source in selectedSourceMetadata.OrderBy(s => s.DataSourceId, StringComparer.OrdinalIgnoreCase))
            {
                sb.AppendLine($"- [{source.DataSourceId}] ({source.EndpointUrl}): {source.LlmSummaryPrompt.Trim()}");
            }
        }

        return sb.ToString();
    }
}
