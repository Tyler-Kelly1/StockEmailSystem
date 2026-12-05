namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Lifecycle status for durable asynchronous webhook runs (e.g., Apify sentiment actor runs).
/// </summary>
public enum WebhookRunStatus
{
    AwaitingWebhook = 0,
    Completed = 1,
    Failed = 2,
    TimedOut = 3
}

public static class WebhookRunStatusValues
{
    public const string AwaitingWebhook = "AWAITING_WEBHOOK";
    public const string Completed = "COMPLETED";
    public const string Failed = "FAILED";
    public const string TimedOut = "TIMED_OUT";

    public static string ToDatabaseValue(WebhookRunStatus status) => status switch
    {
        WebhookRunStatus.AwaitingWebhook => AwaitingWebhook,
        WebhookRunStatus.Completed => Completed,
        WebhookRunStatus.Failed => Failed,
        WebhookRunStatus.TimedOut => TimedOut,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unsupported WebhookRunStatus.")
    };

    public static WebhookRunStatus FromDatabaseValue(string value) => value.Trim().ToUpperInvariant() switch
    {
        AwaitingWebhook => WebhookRunStatus.AwaitingWebhook,
        Completed => WebhookRunStatus.Completed,
        Failed => WebhookRunStatus.Failed,
        TimedOut => WebhookRunStatus.TimedOut,
        _ => throw new InvalidOperationException($"Unknown WebhookRunStatus database value '{value}'.")
    };
}

/// <summary>
/// Durable in-flight webhook execution record mapped to PostgreSQL table "in_flight_webhook_runs".
/// Replaces process-local ApifyInFlightRunStore so stateless worker containers can yield and resume safely.
/// </summary>
public sealed class InFlightWebhookRun
{
    public string RunId { get; set; } = string.Empty;

    public string DataSourceId { get; set; } = string.Empty;

    public DateOnly EtDate { get; set; }

    public string TimeSlot { get; set; } = string.Empty;

    public string? DefaultDatasetId { get; set; }

    public string ServicesJson { get; set; } = "[]";

    public WebhookRunStatus Status { get; set; } = WebhookRunStatus.AwaitingWebhook;

    public DateTimeOffset TimeoutAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public string? ErrorMessage { get; set; }

    public ICollection<WebhookJobWaiter> Waiters { get; set; } = new List<WebhookJobWaiter>();
}
