namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Subscriber entity mapped to PostgreSQL table "users" (1:1 shared Guid PK with AspNetUsers).
/// </summary>
public sealed class User
{
    public Guid Uuid { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string SubscriptionPlan { get; set; } = "Free";

    public DateTimeOffset CreatedAtUtc { get; set; }

    public ICollection<UserJob> Jobs { get; set; } = new List<UserJob>();
}
