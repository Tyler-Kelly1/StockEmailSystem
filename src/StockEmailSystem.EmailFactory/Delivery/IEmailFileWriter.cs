using MimeKit;

namespace StockEmailSystem.EmailFactory.Delivery;

/// <summary>
/// Persists a constructed <see cref="MimeMessage"/> as an .eml file on disk.
/// </summary>
public interface IEmailFileWriter
{
    Task<string> WriteEmailAsync(
        MimeMessage message,
        Guid correlationId,
        DateTimeOffset generatedAtUtc,
        CancellationToken cancellationToken = default);
}
