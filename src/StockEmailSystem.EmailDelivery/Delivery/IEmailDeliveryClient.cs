namespace StockEmailSystem.EmailDelivery.Delivery;

/// <summary>
/// Dispatches a serialized raw MIME payload via Amazon SES v2 and returns the provider message ID.
/// </summary>
public interface IEmailDeliveryClient
{
    Task<string> SendRawMimeAsync(
        string rawMime,
        string recipientEmail,
        Guid correlationId,
        CancellationToken cancellationToken = default);
}
