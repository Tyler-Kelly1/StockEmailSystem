namespace StockEmailSystem.Domain.Abstractions;

/// <summary>
/// Provides the active prompt hash for a given combination of data sources so prompt edits invalidate cached LLM reports.
/// </summary>
public interface IPromptVersionProvider
{
    string ComputeCombinationPromptHash(IReadOnlyList<string> canonicalDataSources);
}
