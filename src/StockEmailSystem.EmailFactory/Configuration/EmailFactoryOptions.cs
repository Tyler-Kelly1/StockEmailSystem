namespace StockEmailSystem.EmailFactory.Configuration;

/// <summary>
/// Configuration options for MIME email rendering and local file-based email output.
/// </summary>
public sealed class EmailFactoryOptions
{
    public const string SectionName = "EmailFactory";

    public string FromName { get; set; } = "StockEmailSystem Digest";

    public string FromAddress { get; set; } = "digest@stockemailsystem.local";

    public string DefaultToAddress { get; set; } = "subscriber@stockemailsystem.local";

    /// <summary>
    /// Directory where generated .eml files are written while archival/inspection is enabled.
    /// Relative paths resolve against host content root or AppContext.BaseDirectory.
    /// </summary>
    public string OutputDirectory { get; set; } = "emails";

    public bool IncludeListUnsubscribeHeader { get; set; } = true;

    /// <summary>
    /// Whether to write an archival .eml file on disk when generating a digest.
    /// </summary>
    public bool SaveEmlCopy { get; set; } = true;

    /// <summary>
    /// Whether to dispatch the rendered MIME message through Amazon SES v2.
    /// </summary>
    public bool EnableEmailDelivery { get; set; } = true;
}
