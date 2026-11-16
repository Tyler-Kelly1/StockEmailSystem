namespace StockEmailSystem.EmailFactory.Configuration;

/// <summary>
/// Amazon SES v2 API credentials and region settings, injected from configuration and .env variables
/// (AWS_SES_REGION, AWS_ACCESS_KEY_ID, AWS_SECRET_ACCESS_KEY).
/// </summary>
public sealed class AwsSesSettings
{
    public const string SectionName = "EmailFactory:Ses";

    public string Region { get; set; } = "us-east-1";

    public string AccessKeyId { get; set; } = string.Empty;

    public string SecretAccessKey { get; set; } = string.Empty;
}
