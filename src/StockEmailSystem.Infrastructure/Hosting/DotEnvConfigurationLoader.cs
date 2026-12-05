using Microsoft.Extensions.Configuration;

namespace StockEmailSystem.Infrastructure.Hosting;

/// <summary>
/// Loads key=value pairs from the nearest ancestor .env file and dynamically builds
/// .NET configuration overrides (API keys, PostgreSQL connection strings, V3 host knobs,
/// and opt-in AWS SES credentials exclusively for ControlPlane/EmailDelivery hosts).
/// </summary>
public static class DotEnvConfigurationLoader
{
    private static readonly HashSet<string> SesEnvironmentVariableNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "AWS_ACCESS_KEY_ID",
        "AWS_SECRET_ACCESS_KEY",
        "AWS_SES_REGION",
        "AWS_REGION"
    };

    public static void LoadFromAncestorDirectory(bool includeSesCredentials = false)
    {
        var envFilePath = FindDotEnvFile(Directory.GetCurrentDirectory())
            ?? FindDotEnvFile(AppContext.BaseDirectory);

        if (envFilePath is null)
        {
            return;
        }

        foreach (var (key, value) in ParseLines(File.ReadAllLines(envFilePath)))
        {
            if (!includeSesCredentials && SesEnvironmentVariableNames.Contains(key))
            {
                continue;
            }

            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
            {
                Environment.SetEnvironmentVariable(key, value);
            }
        }
    }

    public static IConfigurationBuilder AddDotEnvMappedConfiguration(
        this IConfigurationBuilder configurationBuilder,
        IConfiguration existingConfiguration,
        bool isProduction,
        bool includeSesCredentials = false)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        ArgumentNullException.ThrowIfNull(existingConfiguration);

        var existingSesRegion = includeSesCredentials
            ? FirstNonEmpty(
                existingConfiguration["EmailDelivery:Ses:Region"],
                existingConfiguration["EmailFactory:Ses:Region"])
            : null;

        var overrides = BuildMappedConfigurationOverrides(
            Environment.GetEnvironmentVariable,
            isProduction,
            existingSesRegion: existingSesRegion,
            includeSesCredentials: includeSesCredentials);

        if (overrides.Count > 0)
        {
            configurationBuilder.AddInMemoryCollection(overrides);
        }

        return configurationBuilder;
    }

    public static IReadOnlyDictionary<string, string?> BuildMappedConfigurationOverrides(
        Func<string, string?> getEnvVar,
        bool isProduction,
        string? existingSesRegion = null,
        bool includeSesCredentials = false)
    {
        ArgumentNullException.ThrowIfNull(getEnvVar);

        var mapped = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        MapIfPresent(mapped, getEnvVar, "DEEPSEEK", "ApiKeys:DeepSeek");
        MapIfPresent(mapped, getEnvVar, "DATABENTO_API_KEY", "ApiKeys:Databento");
        MapIfPresent(mapped, getEnvVar, "APIFY_TICKER_SENTIMENT", "ApiKeys:ApifyTickerSentiment");
        MapIfPresent(mapped, getEnvVar, "APIFY_WEBHOOK_SECRET", "Apify:WebhookSecret");
        MapIfPresent(mapped, getEnvVar, "WEBHOOK_INGRESS_URL", "Apify:WebhookCallbackUrl");

        if (includeSesCredentials)
        {
            if (string.IsNullOrWhiteSpace(existingSesRegion))
            {
                var sesRegion = FirstNonEmpty(getEnvVar("AWS_SES_REGION"), getEnvVar("AWS_REGION"));
                if (!string.IsNullOrWhiteSpace(sesRegion))
                {
                    mapped["EmailFactory:Ses:Region"] = sesRegion;
                    mapped["EmailDelivery:Ses:Region"] = sesRegion;
                }
            }

            MapIfPresent(mapped, getEnvVar, "AWS_ACCESS_KEY_ID", "EmailFactory:Ses:AccessKeyId");
            MapIfPresent(mapped, getEnvVar, "AWS_SECRET_ACCESS_KEY", "EmailFactory:Ses:SecretAccessKey");
            MapIfPresent(mapped, getEnvVar, "AWS_ACCESS_KEY_ID", "EmailDelivery:Ses:AccessKeyId");
            MapIfPresent(mapped, getEnvVar, "AWS_SECRET_ACCESS_KEY", "EmailDelivery:Ses:SecretAccessKey");
        }

        MapIfPresent(mapped, getEnvVar, "SCHEDULER_PREPARE_LEAD_MINUTES", "Scheduler:PrepareLeadMinutes");
        MapIfPresent(mapped, getEnvVar, "EMAIL_DELIVERY_MAX_PER_SEC", "EmailDelivery:MaxSendsPerSecond");
        MapIfPresent(mapped, getEnvVar, "JOB_WORKER_CONCURRENCY", "JobWorker:Concurrency");

        var postgresOverride = isProduction
            ? FirstNonEmpty(getEnvVar("POSTGRES_PRODUCTION_CONNECTION_STRING"), getEnvVar("POSTGRES_CONNECTION_STRING"))
            : FirstNonEmpty(getEnvVar("POSTGRES_TEST_CONNECTION_STRING"), getEnvVar("POSTGRES_CONNECTION_STRING"));
        if (!string.IsNullOrWhiteSpace(postgresOverride))
        {
            mapped["ConnectionStrings:Postgres"] = postgresOverride;
        }

        MapIfPresent(mapped, getEnvVar, "REDIS_CONNECTION_STRING", "ConnectionStrings:Redis");

        return mapped;
    }

    public static IReadOnlyDictionary<string, string> ParseLines(IEnumerable<string> rawLines)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawLine in rawLines)
        {
            var line = rawLine.Trim().TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith("export ", StringComparison.OrdinalIgnoreCase))
            {
                line = line["export ".Length..].TrimStart();
            }

            var equalsIndex = line.IndexOf('=');
            if (equalsIndex <= 0)
            {
                continue;
            }

            var key = line[..equalsIndex].Trim();
            var value = line[(equalsIndex + 1)..].Trim();

            if (value.Length >= 2 &&
                ((value.StartsWith('"') && value.EndsWith('"')) ||
                 (value.StartsWith('\'') && value.EndsWith('\''))))
            {
                value = value[1..^1];
            }

            if (!string.IsNullOrWhiteSpace(key))
            {
                result[key] = value;
            }
        }

        return result;
    }

    private static void MapIfPresent(
        IDictionary<string, string?> target,
        Func<string, string?> getEnvVar,
        string envVarName,
        string configKey)
    {
        var value = getEnvVar(envVarName);
        if (!string.IsNullOrWhiteSpace(value))
        {
            target[configKey] = value.Trim();
        }
    }

    private static string? FirstNonEmpty(params string?[] candidates) =>
        candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim();

    private static string? FindDotEnvFile(string startDirectory)
    {
        var dir = new DirectoryInfo(startDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
