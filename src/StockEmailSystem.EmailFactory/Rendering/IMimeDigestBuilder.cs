using MimeKit;
using StockEmailSystem.Domain.Email;

namespace StockEmailSystem.EmailFactory.Rendering;

/// <summary>
/// Renders a <see cref="DigestEmailPayload"/> into a MIME message with HTML and plain-text alternatives.
/// </summary>
public interface IMimeDigestBuilder
{
    MimeMessage BuildDigestMessage(DigestEmailPayload payload);
}
