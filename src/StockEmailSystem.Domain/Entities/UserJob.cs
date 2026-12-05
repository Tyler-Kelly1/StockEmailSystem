namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Recurring daily ET 30-minute scheduled job owned by a user, mapped to PostgreSQL table "users_jobs".
/// </summary>
public sealed class UserJob
{
    public Guid JobId { get; set; }

    public Guid Uuid { get; set; }

    /// <summary>
    /// 24-hour ET (America/New_York) 30-minute time slot ("HH:mm", :00 or :30 only).
    /// </summary>
    public string TriggerTimeStamp { get; set; } = string.Empty;

    public string? DisplayName { get; set; }

    public bool IsEnabled { get; set; } = true;

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public User User { get; set; } = null!;

    public ICollection<UserSelectedService> SelectedServices { get; set; } = new List<UserSelectedService>();
}
