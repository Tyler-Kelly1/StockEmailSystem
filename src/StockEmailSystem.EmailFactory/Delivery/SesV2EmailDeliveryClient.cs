using Amazon;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using StockEmailSystem.EmailFactory.Configuration;

namespace StockEmailSystem.EmailFactory.Delivery;

/// <summary>
/// Amazon SES v2 delivery client using <see cref="IAmazonSimpleEmailServiceV2"/> and injected
/// <see cref="AwsSesSettings"/> credentials.
/// </summary>
public sealed class SesV2EmailDeliveryClient : IEmailDeliveryClient
{
    private readonly AwsSesSettings _sesSettings;
    private readonly ILogger<SesV2EmailDeliveryClient> _logger;
    private readonly Func<IAmazonSimpleEmailServiceV2> _clientFactory;

    [ActivatorUtilitiesConstructor]
    public SesV2EmailDeliveryClient(
        IOptions<AwsSesSettings> sesSettings,
        ILogger<SesV2EmailDeliveryClient> logger)
    {
        _sesSettings = sesSettings.Value;
        _logger = logger;
        _clientFactory = () => new AmazonSimpleEmailServiceV2Client(
            _sesSettings.AccessKeyId,
            _sesSettings.SecretAccessKey,
            RegionEndpoint.GetBySystemName(_sesSettings.Region));
    }

    public SesV2EmailDeliveryClient(
        IOptions<AwsSesSettings> sesSettings,
        ILogger<SesV2EmailDeliveryClient> logger,
        Func<IAmazonSimpleEmailServiceV2> clientFactory)
    {
        _sesSettings = sesSettings.Value;
        _logger = logger;
        _clientFactory = clientFactory ?? throw new ArgumentNullException(nameof(clientFactory));
    }

    public async Task SendEmailAsync(
        MimeMessage message,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ValidateSettings(_sesSettings);

        var fromAddress = message.From.Mailboxes.FirstOrDefault()?.Address
            ?? throw new InvalidOperationException("Cannot send email via Amazon SES v2 without a From address.");
        var toAddresses = message.To.Mailboxes.Select(m => m.Address).ToList();
        if (toAddresses.Count == 0)
        {
            throw new InvalidOperationException("Cannot send email via Amazon SES v2 without at least one To address.");
        }

        await using var rawStream = new MemoryStream();
        await message.WriteToAsync(rawStream, cancellationToken);
        rawStream.Position = 0;

        using var client = _clientFactory();

        _logger.LogInformation(
            "EmailFactory sending MIME digest for CorrelationId {CorrelationId} via Amazon SES v2 ({Region}) from {FromAddress} to [{ToAddresses}]...",
            correlationId,
            _sesSettings.Region,
            fromAddress,
            string.Join(", ", toAddresses));

        var request = new SendEmailRequest
        {
            FromEmailAddress = fromAddress,
            Destination = new Destination
            {
                ToAddresses = toAddresses
            },
            Content = new EmailContent
            {
                Raw = new RawMessage
                {
                    Data = rawStream
                }
            }
        };

        var response = await client.SendEmailAsync(request, cancellationToken);

        _logger.LogInformation(
            "EmailFactory delivered MIME digest for CorrelationId {CorrelationId} via Amazon SES v2 (MessageId: {MessageId}).",
            correlationId,
            response.MessageId);
    }

    private static void ValidateSettings(AwsSesSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Region))
        {
            throw new InvalidOperationException(
                "AWS SES region is not configured. Ensure AWS_SES_REGION in .env or EmailFactory:Ses:Region is set.");
        }

        if (string.IsNullOrWhiteSpace(settings.AccessKeyId))
        {
            throw new InvalidOperationException(
                "AWS access key ID is not configured. Ensure AWS_ACCESS_KEY_ID in .env or EmailFactory:Ses:AccessKeyId is set.");
        }

        if (string.IsNullOrWhiteSpace(settings.SecretAccessKey))
        {
            throw new InvalidOperationException(
                "AWS secret access key is not configured. Ensure AWS_SECRET_ACCESS_KEY in .env or EmailFactory:Ses:SecretAccessKey is set.");
        }
    }
}
