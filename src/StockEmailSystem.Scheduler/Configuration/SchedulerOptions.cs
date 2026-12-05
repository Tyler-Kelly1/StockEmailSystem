namespace StockEmailSystem.Scheduler.Configuration;

/// <summary>
/// Configuration knobs for Control-Plane Scheduler fan-out and Cache Control .NET housekeeping.
/// </summary>
public sealed class SchedulerOptions
{
    public const string SectionName = "Scheduler";

    /// <summary>
    /// Minutes before the target 30-minute ET slot when "Start Jobs" fans out worker tasks (default 15m).
    /// </summary>
    public int PrepareLeadMinutes { get; set; } = 15;

    /// <summary>
    /// Days to retain raw MIME bodies on SENT email_queue rows before stripping raw_mime = NULL.
    /// </summary>
    public int SentMimeRetentionDays { get; set; } = 14;

    /// <summary>
    /// Maximum rows deleted or updated per SQL batch during Cache Control .NET cleanup.
    /// </summary>
    public int CacheCleanupBatchSize { get; set; } = 1000;
}
