using StockEmailSystem.Domain.Email;

namespace StockEmailSystem.Domain.Abstractions;

/// <summary>
/// Abstraction for dispatching the combined digest payload from DataBuilder to EmailFactory (.NET MimeKit -> Amazon SES).
/// </summary>
public interface IEmailFactoryOrchestrator
{
    Task SendDigestAsync(
        DigestEmailPayload digestPayload,
        CancellationToken cancellationToken = default);
}
