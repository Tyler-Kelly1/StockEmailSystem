using MimeKit;

namespace StockEmailSystem.EmailFactory.Delivery;

/// <summary>
/// Persists a constructed <see cref="MimeMessage"/> or serialized raw MIME string as an .eml file on disk.
/// </summary>
public interface IEmailFileWriter
{
    Task<string> WriteEmailAsync(
        MimeMessage message,
        Guid correlationId,
        DateTimeOffset generatedAtUtc,
        CancellationToken cancellationToken = default);

    Task<string> WriteRawMimeAsync(
        string rawMime,
        Guid correlationId,
        DateTimeOffset generatedAtUtc,
        CancellationToken cancellationToken = default);
}
