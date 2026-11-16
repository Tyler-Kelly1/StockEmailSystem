using MimeKit;

namespace StockEmailSystem.EmailFactory.Delivery;

/// <summary>
/// Dispatches a constructed <see cref="MimeMessage"/> over SMTP as the final system delivery action.
/// </summary>
public interface IEmailDeliveryClient
{
    Task SendEmailAsync(
        MimeMessage message,
        Guid correlationId,
        CancellationToken cancellationToken = default);
}
