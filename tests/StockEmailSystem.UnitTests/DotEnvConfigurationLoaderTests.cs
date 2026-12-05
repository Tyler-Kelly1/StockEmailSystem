using FluentAssertions;
using Microsoft.Extensions.Configuration;
using StockEmailSystem.Infrastructure.Hosting;

namespace StockEmailSystem.UnitTests;

public sealed class DotEnvConfigurationLoaderTests
{
    [Fact]
    public void ParseLines_IgnoresCommentsHandlesQuotesAndExportPrefix()
    {
        var lines = new[]
        {
            "\uFEFF# Comment line",
            "   ",
            "\uFEFFDEEPSEEK=sk-test-123",
            "export DATABENTO_API_KEY=\"db-quoted-456\"",
            "APIFY_TICKER_SENTIMENT='apify-single-789'"
        };

        var parsed = DotEnvConfigurationLoader.ParseLines(lines);

        parsed["DEEPSEEK"].Should().Be("sk-test-123");
        parsed["DATABENTO_API_KEY"].Should().Be("db-quoted-456");
        parsed["APIFY_TICKER_SENTIMENT"].Should().Be("apify-single-789");
    }

    [Fact]
    public void BuildMappedConfigurationOverrides_MapsApiKeysWebhooksAndEnvironmentConnectionStrings()
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["DEEPSEEK"] = "ds-key",
            ["DATABENTO_API_KEY"] = "db-key",
            ["APIFY_TICKER_SENTIMENT"] = "apify-key",
            ["APIFY_WEBHOOK_SECRET"] = "whsec-top-secret",
            ["WEBHOOK_INGRESS_URL"] = "https://hooks.example.com/api/webhooks/apify",
            ["AWS_SES_REGION"] = "us-east-2",
            ["AWS_ACCESS_KEY_ID"] = "aws-id",
            ["AWS_SECRET_ACCESS_KEY"] = "aws-secret",
            ["POSTGRES_TEST_CONNECTION_STRING"] = "Host=test-pg",
            ["POSTGRES_PRODUCTION_CONNECTION_STRING"] = "Host=prod-pg",
            ["JOB_WORKER_CONCURRENCY"] = "16"
        };

        string? Lookup(string key) => env.TryGetValue(key, out var val) ? val : null;

        var testConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(DotEnvConfigurationLoader.BuildMappedConfigurationOverrides(
                Lookup,
                isProduction: false,
                includeSesCredentials: true))
            .Build();

        testConfig["ApiKeys:DeepSeek"].Should().Be("ds-key");
        testConfig["ApiKeys:Databento"].Should().Be("db-key");
        testConfig["ApiKeys:ApifyTickerSentiment"].Should().Be("apify-key");
        testConfig["Apify:WebhookSecret"].Should().Be("whsec-top-secret");
        testConfig["Apify:WebhookCallbackUrl"].Should().Be("https://hooks.example.com/api/webhooks/apify");
        testConfig["EmailDelivery:Ses:Region"].Should().Be("us-east-2");
        testConfig["EmailDelivery:Ses:AccessKeyId"].Should().Be("aws-id");
        testConfig["EmailDelivery:Ses:SecretAccessKey"].Should().Be("aws-secret");
        testConfig["ConnectionStrings:Postgres"].Should().Be("Host=test-pg");
        testConfig["JobWorker:Concurrency"].Should().Be("16");

        var prodOverrides = DotEnvConfigurationLoader.BuildMappedConfigurationOverrides(
            Lookup,
            isProduction: true,
            existingSesRegion: "us-east-1",
            includeSesCredentials: true);
        prodOverrides["ConnectionStrings:Postgres"].Should().Be("Host=prod-pg");
        prodOverrides.Should().NotContainKey("EmailDelivery:Ses:Region");
    }

    [Fact]
    public void BuildMappedConfigurationOverrides_GatesAwsSesCredentialsBehindIncludeSesCredentialsFlag()
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["DEEPSEEK"] = "ds-key",
            ["AWS_SES_REGION"] = "us-east-2",
            ["AWS_ACCESS_KEY_ID"] = "aws-id",
            ["AWS_SECRET_ACCESS_KEY"] = "aws-secret",
            ["POSTGRES_TEST_CONNECTION_STRING"] = "Host=test-pg"
        };

        string? Lookup(string key) => env.TryGetValue(key, out var val) ? val : null;

        // Default (includeSesCredentials: false) MUST exclude all AWS SES keys for JobWorker & WebApi isolation
        var withoutSes = DotEnvConfigurationLoader.BuildMappedConfigurationOverrides(Lookup, isProduction: false);

        withoutSes["ApiKeys:DeepSeek"].Should().Be("ds-key");
        withoutSes["ConnectionStrings:Postgres"].Should().Be("Host=test-pg");
        withoutSes.Keys.Should().NotContain(k => k.StartsWith("EmailDelivery:Ses:", StringComparison.OrdinalIgnoreCase));
        withoutSes.Keys.Should().NotContain(k => k.StartsWith("EmailFactory:Ses:", StringComparison.OrdinalIgnoreCase));
    }
}
