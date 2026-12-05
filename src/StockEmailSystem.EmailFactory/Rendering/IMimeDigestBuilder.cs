using MimeKit;
using StockEmailSystem.Domain.Email;

namespace StockEmailSystem.EmailFactory.Rendering;

/// <summary>
/// Result of rendering a <see cref="DigestEmailPayload"/> to a MimeMessage and serialized raw MIME string.
/// </summary>
public sealed record RenderedMimeDigest(
    string Subject,
    string RawMime,
    MimeMessage Message);

/// <summary>
/// Pure stateless renderer that converts a <see cref="DigestEmailPayload"/> into a MIME message
/// with HTML and plain-text alternatives and serializes it for storage in public.email_queue.
/// </summary>
public interface IMimeDigestBuilder
{
    MimeMessage BuildDigestMessage(DigestEmailPayload payload);

    Task<string> SerializeToRawMimeAsync(
        MimeMessage message,
        CancellationToken cancellationToken = default);

    Task<RenderedMimeDigest> RenderToRawMimeAsync(
        DigestEmailPayload payload,
        CancellationToken cancellationToken = default);
}
