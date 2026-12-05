namespace StockEmailSystem.EmailFactory.Configuration;

/// <summary>
/// Configuration options for pure stateless MIME email rendering and optional local .eml archival.
/// Contains zero AWS SES credentials or delivery configuration (least-privilege worker isolation).
/// </summary>
public sealed class EmailFactoryOptions
{
    public const string SectionName = "EmailFactory";

    public string FromName { get; set; } = "StockEmailSystem Digest";

    public string FromAddress { get; set; } = "digest@stockemailsystem.local";

    public string DefaultToAddress { get; set; } = "subscriber@stockemailsystem.local";

    /// <summary>
    /// Directory where archival .eml files are written when file output is enabled.
    /// Relative paths resolve against host content root or AppContext.BaseDirectory.
    /// </summary>
    public string OutputDirectory { get; set; } = "emails";

    public bool IncludeListUnsubscribeHeader { get; set; } = true;
}
