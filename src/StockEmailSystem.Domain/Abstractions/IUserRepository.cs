using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Domain.Abstractions;

/// <summary>
/// Repository abstraction for CRUD operations against the PostgreSQL "users" table (UUID PK).
/// </summary>
public interface IUserRepository
{
    Task<IReadOnlyList<User>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<User?> GetByUuidAsync(Guid uuid, CancellationToken cancellationToken = default);

    Task<User?> GetByUserNameAsync(string userName, CancellationToken cancellationToken = default);

    Task<User> AddAsync(User user, CancellationToken cancellationToken = default);

    Task<User> UpdateAsync(User user, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid uuid, CancellationToken cancellationToken = default);
}
