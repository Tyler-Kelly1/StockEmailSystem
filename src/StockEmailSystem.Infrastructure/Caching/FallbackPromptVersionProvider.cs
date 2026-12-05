using System.Security.Cryptography;
using System.Text;
using StockEmailSystem.Domain.Abstractions;

namespace StockEmailSystem.Infrastructure.Caching;

/// <summary>
/// Default deterministic prompt version hash provider overridden by DataService's ConfigPromptVersionProvider.
/// </summary>
public sealed class FallbackPromptVersionProvider : IPromptVersionProvider
{
    public string ComputeCombinationPromptHash(IReadOnlyList<string> canonicalDataSources)
    {
        var input = string.Join("|", canonicalDataSources.OrderBy(s => s, StringComparer.OrdinalIgnoreCase));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash)[..12].ToLowerInvariant();
    }
}
