namespace StockEmailSystem.EmailDelivery.Configuration;

/// <summary>
/// Configuration knobs for Control-Plane EmailQueue .NET, Release Gate, and SES throttling.
/// </summary>
public sealed class EmailDeliveryOptions
{
    public const string SectionName = "EmailDelivery";

    public int MaxSendsPerSecond { get; set; } = 10;

    public int ReleaseGraceWindowMinutes { get; set; } = 20;

    public int MaxDeliveryRetries { get; set; } = 3;

    public bool EnableEmailDelivery { get; set; } = true;

    public bool SaveEmlCopy { get; set; } = false;

    public string FallbackFromAddress { get; set; } = "digest@stockemailsystem.local";
}
