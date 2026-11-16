namespace StockEmailSystem.Domain.Entities;

/// <summary>
/// Subscriber entity mapped to PostgreSQL table "users" (uuid, username, email).
/// </summary>
public sealed class User
{
    public Guid Uuid { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public ICollection<UserJob> Jobs { get; set; } = new List<UserJob>();
}
