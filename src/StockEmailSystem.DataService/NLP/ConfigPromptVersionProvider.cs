using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.Domain.Abstractions;

namespace StockEmailSystem.DataService.NLP;

/// <summary>
/// Computes a deterministic SHA256 hash over the Master Prompt, ModelType, and selected sources'
/// appsettings-injected LlmSummaryPrompts so prompt edits automatically bust stale cached LLM reports.
/// </summary>
public sealed class ConfigPromptVersionProvider : IPromptVersionProvider
{
    private readonly DataSourcesOptions _dataSourcesOptions;
    private readonly ModelSettings _modelSettings;

    public ConfigPromptVersionProvider(
        IOptions<DataSourcesOptions> dataSourcesOptions,
        IOptions<ModelSettings> modelSettings)
    {
        _dataSourcesOptions = dataSourcesOptions.Value;
        _modelSettings = modelSettings.Value;
    }

    public string ComputeCombinationPromptHash(IReadOnlyList<string> canonicalDataSources)
    {
        var sb = new StringBuilder();
        sb.Append(_modelSettings.ModelType).Append('|');
        sb.Append(LlmMasterPrompts.MasterFinancialAnalystPrompt).Append('|');

        foreach (var sourceId in canonicalDataSources.OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
        {
            var settings = _dataSourcesOptions.GetSettings(sourceId);
            sb.Append(sourceId)
              .Append('=')
              .Append(settings?.LlmSummaryPrompt ?? string.Empty)
              .Append('|');
        }

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(bytes)[..12].ToLowerInvariant();
    }
}
