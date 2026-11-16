using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Email;
using StockEmailSystem.EmailFactory.Configuration;
using StockEmailSystem.EmailFactory.Delivery;
using StockEmailSystem.EmailFactory.Rendering;

namespace StockEmailSystem.EmailFactory.Orchestration;

/// <summary>
/// Builds a modular MIME digest via MimeKit, optionally saves a local .eml copy,
/// and dispatches the message through Amazon SES v2.
/// </summary>
public sealed class EmailFactoryOrchestrator : IEmailFactoryOrchestrator
{
    private readonly IMimeDigestBuilder _mimeDigestBuilder;
    private readonly IEmailFileWriter _emailFileWriter;
    private readonly IEmailDeliveryClient _emailDeliveryClient;
    private readonly EmailFactoryOptions _options;
    private readonly ILogger<EmailFactoryOrchestrator> _logger;

    public EmailFactoryOrchestrator(
        IMimeDigestBuilder mimeDigestBuilder,
        IEmailFileWriter emailFileWriter,
        IEmailDeliveryClient emailDeliveryClient,
        IOptions<EmailFactoryOptions> options,
        ILogger<EmailFactoryOrchestrator> logger)
    {
        _mimeDigestBuilder = mimeDigestBuilder;
        _emailFileWriter = emailFileWriter;
        _emailDeliveryClient = emailDeliveryClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendDigestAsync(
        DigestEmailPayload digestPayload,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(digestPayload);

        var message = _mimeDigestBuilder.BuildDigestMessage(digestPayload);

        string? filePath = null;
        if (_options.SaveEmlCopy)
        {
            filePath = await _emailFileWriter.WriteEmailAsync(
                message,
                digestPayload.CorrelationId,
                digestPayload.GeneratedAtUtc,
                cancellationToken);
        }

        if (_options.EnableEmailDelivery)
        {
            await _emailDeliveryClient.SendEmailAsync(
                message,
                digestPayload.CorrelationId,
                cancellationToken);
        }

        var recipients = string.Join(", ", message.To.Mailboxes.Select(m => m.Address));

        _logger.LogInformation(
            "EmailFactory completed digest for CorrelationId {CorrelationId} to [{Recipients}] with {ServiceCount} service block(s) (SavedEml: {SavedEml}, SesDelivered: {SesDelivered}, FilePath: {FilePath})",
            digestPayload.CorrelationId,
            recipients,
            digestPayload.ServiceBlocks.Count,
            _options.SaveEmlCopy,
            _options.EnableEmailDelivery,
            filePath ?? "disabled");
    }
}
