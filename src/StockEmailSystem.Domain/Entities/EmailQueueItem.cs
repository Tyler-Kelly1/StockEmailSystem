namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Delivery lifecycle status for durable rendered digest emails in PostgreSQL table "email_queue".
/// </summary>
public enum EmailQueueStatus
{
    Queued = 0,
    ReleaseRequested = 1,
    Sending = 2,
    Sent = 3,
    Failed = 4,
    Cancelled = 5,
    MissedWindow = 6
}

public static class EmailQueueStatusValues
{
    public const string Queued = "QUEUED";
    public const string ReleaseRequested = "RELEASE_REQUESTED";
    public const string Sending = "SENDING";
    public const string Sent = "SENT";
    public const string Failed = "FAILED";
    public const string Cancelled = "CANCELLED";
    public const string MissedWindow = "MISSED_WINDOW";

    public static string ToDatabaseValue(EmailQueueStatus status) => status switch
    {
        EmailQueueStatus.Queued => Queued,
        EmailQueueStatus.ReleaseRequested => ReleaseRequested,
        EmailQueueStatus.Sending => Sending,
        EmailQueueStatus.Sent => Sent,
        EmailQueueStatus.Failed => Failed,
        EmailQueueStatus.Cancelled => Cancelled,
        EmailQueueStatus.MissedWindow => MissedWindow,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unsupported EmailQueueStatus.")
    };

    public static EmailQueueStatus FromDatabaseValue(string value) => value.Trim().ToUpperInvariant() switch
    {
        Queued => EmailQueueStatus.Queued,
        ReleaseRequested => EmailQueueStatus.ReleaseRequested,
        Sending => EmailQueueStatus.Sending,
        Sent => EmailQueueStatus.Sent,
        Failed => EmailQueueStatus.Failed,
        Cancelled => EmailQueueStatus.Cancelled,
        MissedWindow => EmailQueueStatus.MissedWindow,
        _ => throw new InvalidOperationException($"Unknown EmailQueueStatus database value '{value}'.")
    };
}

/// <summary>
/// Durable rendered digest email entry mapped to PostgreSQL table "email_queue".
/// Protected by unique constraint UQ_email_queue_job_slot on (job_id, et_date, time_slot).
/// </summary>
public sealed class EmailQueueItem
{
    public Guid QueueId { get; set; }

    public Guid JobId { get; set; }

    public Guid UserUuid { get; set; }

    public DateOnly EtDate { get; set; }

    public string TimeSlot { get; set; } = string.Empty;

    public EmailQueueStatus Status { get; set; } = EmailQueueStatus.Queued;

    public string RecipientEmail { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string? RawMime { get; set; }

    public int ServiceCount { get; set; }

    public bool IsDegraded { get; set; }

    public DateTimeOffset ReleaseAtUtc { get; set; }

    public DateTimeOffset? ReleaseGraceUntilUtc { get; set; }

    public DateTimeOffset? SentAtUtc { get; set; }

    public string? SesMessageId { get; set; }

    public int RetryCount { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public User? User { get; set; }
}
