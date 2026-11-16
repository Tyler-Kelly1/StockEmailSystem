using FluentAssertions;
using Microsoft.Extensions.Configuration;
using StockEmailSystem.Api;

namespace StockEmailSystem.UnitTests;

public sealed class DotEnvConfigurationLoaderTests
{
    [Fact]
    public void ParseLines_IgnoresCommentsHandlesQuotesAndExportPrefix()
    {
        var lines = new[]
        {
            "# Comment line",
            "   ",
            "DEEPSEEK=sk-test-123",
            "export DATABENTO_API_KEY=\"db-quoted-456\"",
            "APIFY_TICKER_SENTIMENT='apify-single-789'"
        };

        var parsed = DotEnvConfigurationLoader.ParseLines(lines);

        parsed["DEEPSEEK"].Should().Be("sk-test-123");
        parsed["DATABENTO_API_KEY"].Should().Be("db-quoted-456");
        parsed["APIFY_TICKER_SENTIMENT"].Should().Be("apify-single-789");
    }

    [Fact]
    public void BuildMappedConfigurationOverrides_MapsApiKeysSesAndEnvironmentConnectionStrings()
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["DEEPSEEK"] = "ds-key",
            ["DATABENTO_API_KEY"] = "db-key",
            ["APIFY_TICKER_SENTIMENT"] = "apify-key",
            ["AWS_SES_REGION"] = "us-east-2",
            ["AWS_ACCESS_KEY_ID"] = "aws-id",
            ["AWS_SECRET_ACCESS_KEY"] = "aws-secret",
            ["POSTGRES_TEST_CONNECTION_STRING"] = "Host=test-pg",
            ["POSTGRES_PRODUCTION_CONNECTION_STRING"] = "Host=prod-pg",
            ["REDIS_CONNECTION_STRING"] = "localhost:6379"
        };

        string? Lookup(string key) => env.TryGetValue(key, out var val) ? val : null;

        var testConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ApiKeys:DeepSeek"] = "",
                ["ApiKeys:Databento"] = "",
                ["ApiKeys:ApifyTickerSentiment"] = ""
            })
            .AddInMemoryCollection(DotEnvConfigurationLoader.BuildMappedConfigurationOverrides(Lookup, isProduction: false))
            .Build();

        testConfig["ApiKeys:DeepSeek"].Should().Be("ds-key");
        testConfig["ApiKeys:Databento"].Should().Be("db-key");
        testConfig["ApiKeys:ApifyTickerSentiment"].Should().Be("apify-key");
        testConfig["EmailFactory:Ses:Region"].Should().Be("us-east-2");
        testConfig["EmailFactory:Ses:AccessKeyId"].Should().Be("aws-id");
        testConfig["EmailFactory:Ses:SecretAccessKey"].Should().Be("aws-secret");
        testConfig["ConnectionStrings:Postgres"].Should().Be("Host=test-pg");
        testConfig["ConnectionStrings:Redis"].Should().Be("localhost:6379");

        var prodOverrides = DotEnvConfigurationLoader.BuildMappedConfigurationOverrides(Lookup, isProduction: true, existingSesRegion: "us-east-1");
        prodOverrides["ConnectionStrings:Postgres"].Should().Be("Host=prod-pg");
        prodOverrides.Should().NotContainKey("EmailFactory:Ses:Region");
    }
}
