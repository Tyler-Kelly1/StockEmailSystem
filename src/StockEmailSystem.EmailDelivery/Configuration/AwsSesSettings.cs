namespace StockEmailSystem.EmailDelivery.Configuration;

/// <summary>
/// Amazon SES v2 API credentials and region settings injected exclusively into ControlPlane / EmailDelivery.
/// </summary>
public sealed class AwsSesSettings
{
    public const string SectionName = "EmailDelivery:Ses";

    public string Region { get; set; } = "us-east-1";

    public string AccessKeyId { get; set; } = string.Empty;

    public string SecretAccessKey { get; set; } = string.Empty;
}
