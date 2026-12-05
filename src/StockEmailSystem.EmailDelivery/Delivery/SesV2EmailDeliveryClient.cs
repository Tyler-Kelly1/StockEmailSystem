using System.Text;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using StockEmailSystem.EmailDelivery.Configuration;

namespace StockEmailSystem.EmailDelivery.Delivery;

/// <summary>
/// Amazon SES v2 delivery client backed by a singleton DI-injected <see cref="IAmazonSimpleEmailServiceV2"/>.
/// Never constructs per-email AWS SDK clients.
/// </summary>
public sealed class SesV2EmailDeliveryClient : IEmailDeliveryClient
{
    private readonly IAmazonSimpleEmailServiceV2 _sesClient;
    private readonly AwsSesSettings _sesSettings;
    private readonly EmailDeliveryOptions _deliveryOptions;
    private readonly ILogger<SesV2EmailDeliveryClient> _logger;

    public SesV2EmailDeliveryClient(
        IAmazonSimpleEmailServiceV2 sesClient,
        IOptions<AwsSesSettings> sesSettings,
        IOptions<EmailDeliveryOptions> deliveryOptions,
        ILogger<SesV2EmailDeliveryClient> logger)
    {
        _sesClient = sesClient ?? throw new ArgumentNullException(nameof(sesClient));
        _sesSettings = sesSettings.Value;
        _deliveryOptions = deliveryOptions.Value;
        _logger = logger;
    }

    public async Task<string> SendRawMimeAsync(
        string rawMime,
        string recipientEmail,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawMime);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipientEmail);
        ValidateSettings(_sesSettings);

        var rawBytes = Encoding.UTF8.GetBytes(rawMime);
        await using var rawStream = new MemoryStream(rawBytes);

        var fromAddress = ResolveFromAddress(rawBytes, _deliveryOptions.FallbackFromAddress);
        var trimmedRecipient = recipientEmail.Trim();

        _logger.LogInformation(
            "[EmailDelivery] Sending raw MIME digest for CorrelationId {CorrelationId} via Amazon SES v2 ({Region}) from {FromAddress} to {Recipient}.",
            correlationId,
            _sesSettings.Region,
            fromAddress,
            trimmedRecipient);

        var request = new SendEmailRequest
        {
            FromEmailAddress = fromAddress,
            Destination = new Destination
            {
                ToAddresses = [trimmedRecipient]
            },
            Content = new EmailContent
            {
                Raw = new RawMessage
                {
                    Data = rawStream
                }
            }
        };

        var response = await _sesClient.SendEmailAsync(request, cancellationToken);
        var messageId = string.IsNullOrWhiteSpace(response?.MessageId)
            ? $"ses-{correlationId:N}"
            : response.MessageId;

        _logger.LogInformation(
            "[EmailDelivery] Delivered digest for CorrelationId {CorrelationId} via Amazon SES v2 (MessageId: {MessageId}).",
            correlationId,
            messageId);

        return messageId;
    }

    private static string ResolveFromAddress(byte[] rawBytes, string fallbackFromAddress)
    {
        try
        {
            using var parseStream = new MemoryStream(rawBytes, writable: false);
            var headers = HeaderList.Load(parseStream);
            var fromHeader = headers[HeaderId.From];
            if (!string.IsNullOrWhiteSpace(fromHeader) &&
                InternetAddressList.TryParse(fromHeader, out var parsed) &&
                parsed.Mailboxes.FirstOrDefault() is { Address.Length: > 0 } mailbox)
            {
                return mailbox.Address;
            }
        }
        catch (FormatException)
        {
            // Fall back cleanly if raw MIME From header cannot be parsed.
        }

        if (string.IsNullOrWhiteSpace(fallbackFromAddress))
        {
            throw new InvalidOperationException("Cannot send email via Amazon SES v2 without a From address.");
        }

        return fallbackFromAddress.Trim();
    }

    private static void ValidateSettings(AwsSesSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Region))
        {
            throw new InvalidOperationException(
                "AWS SES region is not configured. Ensure AWS_SES_REGION in .env or EmailDelivery:Ses:Region is set.");
        }

        if (string.IsNullOrWhiteSpace(settings.AccessKeyId))
        {
            throw new InvalidOperationException(
                "AWS access key ID is not configured. Ensure AWS_ACCESS_KEY_ID in .env or EmailDelivery:Ses:AccessKeyId is set.");
        }

        if (string.IsNullOrWhiteSpace(settings.SecretAccessKey))
        {
            throw new InvalidOperationException(
                "AWS secret access key is not configured. Ensure AWS_SECRET_ACCESS_KEY in .env or EmailDelivery:Ses:SecretAccessKey is set.");
        }
    }
}
