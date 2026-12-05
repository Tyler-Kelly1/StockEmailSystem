namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Durable waiter linking a scheduled user job execution to a pending external webhook run.
/// Mapped to PostgreSQL table "webhook_job_waiters".
/// </summary>
public sealed class WebhookJobWaiter
{
    public Guid WaiterId { get; set; }

    public string RunId { get; set; } = string.Empty;

    public Guid JobId { get; set; }

    public DateOnly EtDate { get; set; }

    public string TimeSlot { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public bool ReleaseImmediately { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public InFlightWebhookRun WebhookRun { get; set; } = null!;
}
