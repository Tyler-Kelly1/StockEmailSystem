using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using MimeKit;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Email;
using StockEmailSystem.EmailFactory.Configuration;

namespace StockEmailSystem.EmailFactory.Rendering;

/// <summary>
/// Builds modular HTML and plain-text MIME digest emails using MimeKit.
/// Renders modular blocks strictly for the services and data sources selected on the user's job.
/// </summary>
public sealed class MimeDigestBuilder : IMimeDigestBuilder
{
    private readonly EmailFactoryOptions _options;

    public MimeDigestBuilder(IOptions<EmailFactoryOptions> options)
    {
        _options = options.Value;
    }

    public MimeMessage BuildDigestMessage(DigestEmailPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var recipientEmail = string.IsNullOrWhiteSpace(payload.RecipientEmail)
            ? _options.DefaultToAddress
            : payload.RecipientEmail.Trim();

        var toAddress = string.IsNullOrWhiteSpace(payload.RecipientUserName)
            ? MailboxAddress.Parse(recipientEmail)
            : new MailboxAddress(payload.RecipientUserName.Trim(), recipientEmail);

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
        message.To.Add(toAddress);
        message.Date = payload.GeneratedAtUtc;
        message.Subject = BuildSubject(payload);
        message.Headers.Add("X-Correlation-Id", payload.CorrelationId.ToString("D"));

        if (_options.IncludeListUnsubscribeHeader)
        {
            message.Headers.Add("List-Unsubscribe", $"<mailto:{_options.FromAddress}?subject=unsubscribe>");
        }

        var bodyBuilder = new BodyBuilder
        {
            TextBody = BuildPlainTextBody(payload),
            HtmlBody = BuildHtmlBody(payload)
        };

        message.Body = bodyBuilder.ToMessageBody();
        return message;
    }

    public async Task<string> SerializeToRawMimeAsync(
        MimeMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        await using var stream = new MemoryStream();
        await message.WriteToAsync(stream, cancellationToken);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public async Task<RenderedMimeDigest> RenderToRawMimeAsync(
        DigestEmailPayload payload,
        CancellationToken cancellationToken = default)
    {
        var message = BuildDigestMessage(payload);
        var rawMime = await SerializeToRawMimeAsync(message, cancellationToken);
        return new RenderedMimeDigest(message.Subject ?? string.Empty, rawMime, message);
    }

    private static string BuildSubject(DigestEmailPayload payload)
    {
        var serviceList = payload.ServiceBlocks.Count > 0
            ? string.Join(", ", payload.ServiceBlocks.Select(s => s.Service.Value))
            : "Market";

        return $"StockEmailSystem Digest ({serviceList}) - {payload.EtDate:MMM dd, yyyy} {payload.TimeSlot.Value} ET";
    }

    private static string BuildPlainTextBody(DigestEmailPayload payload)
    {
        var sb = new StringBuilder();
        var easternTime = EasternTimeHelper.ToEastern(payload.GeneratedAtUtc);
        var summary = payload.ExecutiveSummary;

        sb.AppendLine("STOCK EMAIL SYSTEM - MODULAR MARKET INTELLIGENCE DIGEST");
        sb.AppendLine(new string('=', 60));
        if (!string.IsNullOrWhiteSpace(payload.RecipientUserName))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"Prepared for: {payload.RecipientUserName.Trim()}");
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"ET Schedule Slot: {payload.EtDate:yyyy-MM-dd} {payload.TimeSlot.Value} ET");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Generated: {easternTime:yyyy-MM-dd HH:mm:ss zzz} ({payload.GeneratedAtUtc:O})");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Correlation ID: {payload.CorrelationId:D}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Headline: {summary.Headline}");
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"Coverage: {summary.TotalServices} service(s) | Path 1st Cache Hits: {summary.FirstPathCacheHits} | Path 2nd Enriched: {summary.SecondPathEnriched}");
        sb.AppendLine();

        foreach (var block in payload.ServiceBlocks)
        {
            AppendPlainTextServiceBlock(sb, block);
        }

        return sb.ToString();
    }

    private static void AppendPlainTextServiceBlock(StringBuilder sb, ServiceDigestBlock block)
    {
        sb.AppendLine(new string('-', 60));

        if (block.IsUnavailable)
        {
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"[{block.Service.Value}] Sources: {string.Join(", ", block.SelectedDataSources)} | SERVICE TEMPORARILY UNAVAILABLE");
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"Notice: {block.UnavailableReason ?? "All selected data sources were temporarily unavailable for this digest slot."}");
            sb.AppendLine();
            return;
        }

        var signalText = !string.IsNullOrWhiteSpace(block.Analysis.OverallSignal)
            ? $" | {block.Analysis.OverallSignal.ToUpperInvariant()}" + (block.Analysis.SentimentScore.HasValue ? $" ({block.Analysis.SentimentScore}/100)" : string.Empty)
            : string.Empty;

        sb.AppendLine(CultureInfo.InvariantCulture,
            $"[{block.Service.Value}] Sources: {string.Join(", ", block.SelectedDataSources)}{signalText}");

        if (block.DegradedSources is { Count: > 0 })
        {
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"Warning: Partial data — unavailable: {string.Join(", ", block.DegradedSources)}");
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"Headline: {block.Analysis.Headline}");

        foreach (var rawPayload in block.SourcePayloads)
        {
            AppendPlainTextSourceBlock(sb, rawPayload);
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"Summary ({block.Analysis.ModelUsed}): {block.Analysis.Summary}");

        if (block.Analysis.KeyTakeaways.Count > 0)
        {
            sb.AppendLine("Key Takeaways:");
            foreach (var item in block.Analysis.KeyTakeaways)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"  + {item}");
            }
        }

        if (block.Analysis.WatchItems.Count > 0)
        {
            sb.AppendLine("Watch Items:");
            foreach (var item in block.Analysis.WatchItems)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"  - {item}");
            }
        }

        sb.AppendLine();
    }

    private static void AppendPlainTextSourceBlock(StringBuilder sb, DataSourceRawPayload rawPayload)
    {
        if (rawPayload.PriceSnapshot is { } price)
        {
            var changeText = price.DailyChangePercent.HasValue
                ? FormatSignedPercent(price.DailyChangePercent.Value)
                : "N/A";
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"  [Databento] Close ${price.Close:F2} ({changeText}) | O ${price.Open:F2} H ${price.High:F2} L ${price.Low:F2} | Vol {price.Volume:N0}");
            return;
        }

        if (rawPayload.Sentiment is { } sentiment)
        {
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"  [ApifySentiment] Signal {sentiment.SentimentSignal} | Rank #{sentiment.Rank} ({FormatSignedInt(sentiment.RankChange)}) | Mentions {sentiment.Mentions24h:N0} ({FormatSignedPercent(sentiment.MentionChangePercent)}) | Upvotes {sentiment.Upvotes24h:N0}");
            return;
        }

        if (rawPayload.ArbitraryData is { } arbitrary)
        {
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"  [{arbitrary.Source}] Message: {arbitrary.Message}");
            return;
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"  [{rawPayload.DataSourceId}] {rawPayload.RawJson}");
    }

    private static string BuildHtmlBody(DigestEmailPayload payload)
    {
        var sb = new StringBuilder();
        var easternTime = EasternTimeHelper.ToEastern(payload.GeneratedAtUtc);
        var summary = payload.ExecutiveSummary;

        sb.Append("""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1.0" />
              <title>StockEmailSystem Modular Digest</title>
            </head>
            <body style="margin:0;padding:0;background-color:#f3f5f9;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;color:#1a202c;">
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="background-color:#f3f5f9;padding:24px 12px;">
                <tr>
                  <td align="center">
                    <table role="presentation" width="680" cellspacing="0" cellpadding="0" style="max-width:680px;width:100%;background-color:#ffffff;border-radius:10px;overflow:hidden;border:1px solid #e2e8f0;">
            """);

        AppendHtmlHeaderBlock(sb, payload, easternTime, summary);
        AppendHtmlExecutiveSummaryBlock(sb, summary);

        sb.Append("""
                      <tr>
                        <td style="padding:24px 28px;">
            """);

        foreach (var block in payload.ServiceBlocks)
        {
            AppendHtmlServiceBlock(sb, block);
        }

        sb.Append("""
                        </td>
                      </tr>
                      <tr>
                        <td style="padding:16px 28px;background-color:#f8fafc;border-top:1px solid #e2e8f0;font-size:12px;color:#64748b;">
                          Generated by StockEmailSystem (.NET MimeKit modular digest blocks). Each card reflects only your selected data sources.
                        </td>
                      </tr>
                    </table>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """);

        return sb.ToString();
    }

    private static void AppendHtmlHeaderBlock(
        StringBuilder sb,
        DigestEmailPayload payload,
        DateTimeOffset easternTime,
        DigestExecutiveSummary summary)
    {
        sb.Append("""
                      <tr>
                        <td style="background-color:#0f172a;color:#ffffff;padding:24px 28px;">
                          <div style="font-size:12px;letter-spacing:1.2px;text-transform:uppercase;color:#94a3b8;">StockEmailSystem Digest</div>
            """);

        if (!string.IsNullOrWhiteSpace(payload.RecipientUserName))
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"<div style=\"font-size:13px;color:#93c5fd;margin-top:4px;\">Prepared for {Encode(payload.RecipientUserName.Trim())}</div>");
        }

        sb.Append(CultureInfo.InvariantCulture,
            $"<h1 style=\"margin:8px 0 6px 0;font-size:22px;line-height:1.3;color:#ffffff;\">{Encode(summary.Headline)}</h1>");
        sb.Append(CultureInfo.InvariantCulture,
            $"<div style=\"font-size:13px;color:#cbd5e1;\">Slot {Encode(payload.EtDate.ToString("MMM dd, yyyy", CultureInfo.InvariantCulture))} {Encode(payload.TimeSlot.Value)} ET &bull; Generated {Encode(easternTime.ToString("HH:mm", CultureInfo.InvariantCulture))} ET &bull; Correlation {Encode(payload.CorrelationId.ToString("D"))}</div>");

        sb.Append("""
                        </td>
                      </tr>
            """);
    }

    private static void AppendHtmlExecutiveSummaryBlock(StringBuilder sb, DigestExecutiveSummary summary)
    {
        sb.Append("""
                      <tr>
                        <td style="padding:18px 28px;background-color:#f8fafc;border-bottom:1px solid #e2e8f0;">
                          <table role="presentation" width="100%" cellspacing="0" cellpadding="0">
                            <tr>
            """);

        AppendSummaryMetricCell(sb, "Services", summary.TotalServices.ToString(CultureInfo.InvariantCulture), "#0f172a");
        AppendSummaryMetricCell(sb, "Bullish", summary.BullishCount.ToString(CultureInfo.InvariantCulture), "#15803d");
        AppendSummaryMetricCell(sb, "Neutral", summary.NeutralCount.ToString(CultureInfo.InvariantCulture), "#475569");
        AppendSummaryMetricCell(sb, "Bearish", summary.BearishCount.ToString(CultureInfo.InvariantCulture), "#b91c1c");
        AppendSummaryMetricCell(sb, "Cache / 2nd", $"{summary.FirstPathCacheHits} / {summary.SecondPathEnriched}", "#1d4ed8");

        sb.Append("""
                            </tr>
                          </table>
                        </td>
                      </tr>
            """);
    }

    private static void AppendSummaryMetricCell(StringBuilder sb, string label, string value, string valueColor)
    {
        sb.Append(CultureInfo.InvariantCulture,
            $"<td style=\"padding:4px 8px;text-align:center;\"><div style=\"font-size:11px;text-transform:uppercase;color:#64748b;\">{Encode(label)}</div><div style=\"font-size:18px;font-weight:700;color:{valueColor};margin-top:2px;\">{Encode(value)}</div></td>");
    }

    private static void AppendHtmlServiceBlock(StringBuilder sb, ServiceDigestBlock block)
    {
        sb.Append("""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="border:1px solid #e2e8f0;border-radius:8px;margin-bottom:20px;overflow:hidden;">
              <tr>
                <td style="padding:16px 20px;background-color:#ffffff;">
                  <table role="presentation" width="100%" cellspacing="0" cellpadding="0">
                    <tr>
            """);

        if (block.IsUnavailable)
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"<td style=\"vertical-align:middle;\"><span style=\"font-size:20px;font-weight:700;color:#0f172a;\">{Encode(block.Service.Value)}</span>");
            sb.Append(" <span style=\"display:inline-block;margin-left:8px;padding:3px 10px;border-radius:999px;font-size:12px;font-weight:600;background-color:#fef3c7;color:#92400e;\">Temporarily Unavailable</span></td>");
            sb.Append(CultureInfo.InvariantCulture,
                $"<td align=\"right\" style=\"vertical-align:middle;font-size:12px;color:#64748b;\">Sources: {Encode(string.Join(", ", block.SelectedDataSources))}</td>");
            sb.Append("""
                    </tr>
                  </table>
            """);
            sb.Append(CultureInfo.InvariantCulture,
                $"<div style=\"margin-top:12px;background-color:#fffbeb;border:1px solid #fcd34d;border-radius:6px;padding:12px 14px;font-size:13px;color:#78350f;\"><strong>Service temporarily unavailable:</strong> {Encode(block.UnavailableReason ?? "All selected data sources were temporarily unavailable for this digest slot.")}</div>");
            sb.Append("""
                </td>
              </tr>
            </table>
            """);
            return;
        }

        sb.Append(CultureInfo.InvariantCulture,
            $"<td style=\"vertical-align:middle;\"><span style=\"font-size:20px;font-weight:700;color:#0f172a;\">{Encode(block.Service.Value)}</span>");

        if (!string.IsNullOrWhiteSpace(block.Analysis.OverallSignal))
        {
            var (badgeBg, badgeFg) = GetSignalColors(block.Analysis.OverallSignal);
            var scoreText = block.Analysis.SentimentScore.HasValue
                ? $" &bull; {block.Analysis.SentimentScore.Value}/100"
                : string.Empty;
            sb.Append(CultureInfo.InvariantCulture,
                $" <span style=\"display:inline-block;margin-left:8px;padding:3px 10px;border-radius:999px;font-size:12px;font-weight:600;background-color:{badgeBg};color:{badgeFg};\">{Encode(block.Analysis.OverallSignal)}{scoreText}</span>");
        }

        sb.Append("</td>");
        sb.Append(CultureInfo.InvariantCulture,
            $"<td align=\"right\" style=\"vertical-align:middle;font-size:12px;color:#64748b;\">Sources: {Encode(string.Join(", ", block.SelectedDataSources))} &bull; {Encode(block.Analysis.ModelUsed)}</td>");

        sb.Append("""
                    </tr>
                  </table>
            """);

        if (block.DegradedSources is { Count: > 0 })
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"<div style=\"margin-top:10px;background-color:#fffbeb;border:1px solid #fcd34d;border-radius:6px;padding:8px 12px;font-size:12px;font-weight:600;color:#92400e;\">Partial data &mdash; unavailable: {Encode(string.Join(", ", block.DegradedSources))}</div>");
        }

        sb.Append(CultureInfo.InvariantCulture,
            $"<h2 style=\"margin:10px 0 12px 0;font-size:16px;line-height:1.4;color:#1e293b;\">{Encode(block.Analysis.Headline)}</h2>");

        // Modular source data blocks: render ONLY the sources actually selected and retrieved
        foreach (var rawPayload in block.SourcePayloads)
        {
            AppendHtmlSourceModuleBlock(sb, rawPayload);
        }

        sb.Append(CultureInfo.InvariantCulture,
            $"<p style=\"margin:14px 0;font-size:14px;line-height:1.6;color:#334155;\">{Encode(block.Analysis.Summary)}</p>");

        AppendHtmlBulletSection(sb, "Key Takeaways", block.Analysis.KeyTakeaways, "#15803d");
        AppendHtmlBulletSection(sb, "Watch Items", block.Analysis.WatchItems, "#b91c1c");

        sb.Append("""
                </td>
              </tr>
            </table>
            """);
    }

    private static void AppendHtmlSourceModuleBlock(StringBuilder sb, DataSourceRawPayload rawPayload)
    {
        sb.Append("<div style=\"background-color:#f8fafc;border:1px solid #e2e8f0;border-radius:6px;padding:10px 12px;font-size:13px;margin-bottom:8px;\">");

        if (rawPayload.PriceSnapshot is { } price)
        {
            var changeText = price.DailyChangePercent.HasValue
                ? FormatSignedPercent(price.DailyChangePercent.Value)
                : "N/A";
            var changeColor = price.DailyChangePercent switch
            {
                > 0 => "#15803d",
                < 0 => "#b91c1c",
                _ => "#475569"
            };

            sb.Append("<div style=\"font-size:11px;text-transform:uppercase;color:#64748b;margin-bottom:4px;\">Price Snapshot (Databento)</div>");
            sb.Append(CultureInfo.InvariantCulture,
                $"<div style=\"font-weight:700;color:#0f172a;\">Close ${price.Close:F2} <span style=\"color:{changeColor};\">({Encode(changeText)})</span></div>");
            sb.Append(CultureInfo.InvariantCulture,
                $"<div style=\"color:#475569;margin-top:2px;\">O ${price.Open:F2} &bull; H ${price.High:F2} &bull; L ${price.Low:F2} &bull; Volume: {price.Volume:N0}</div>");
        }
        else if (rawPayload.Sentiment is { } sentiment)
        {
            sb.Append("<div style=\"font-size:11px;text-transform:uppercase;color:#64748b;margin-bottom:4px;\">Social Sentiment (ApifySentiment)</div>");
            sb.Append(CultureInfo.InvariantCulture,
                $"<div style=\"font-weight:700;color:#0f172a;\">{Encode(sentiment.SentimentSignal)} &bull; Rank #{sentiment.Rank} ({Encode(FormatSignedInt(sentiment.RankChange))})</div>");
            sb.Append(CultureInfo.InvariantCulture,
                $"<div style=\"color:#475569;margin-top:2px;\">Mentions (24h): {sentiment.Mentions24h:N0} ({Encode(FormatSignedPercent(sentiment.MentionChangePercent))}) &bull; Upvotes: {sentiment.Upvotes24h:N0} &bull; Source: {Encode(sentiment.Source)}</div>");
        }
        else if (rawPayload.ArbitraryData is { } arbitrary)
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"<div style=\"font-size:11px;text-transform:uppercase;color:#64748b;margin-bottom:4px;\">Arbitrary Data Source ({Encode(arbitrary.Source)})</div>");
            sb.Append(CultureInfo.InvariantCulture,
                $"<div style=\"font-weight:700;color:#0f172a;\">{Encode(arbitrary.Message)}</div>");
        }
        else
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"<div style=\"font-size:11px;text-transform:uppercase;color:#64748b;margin-bottom:4px;\">{Encode(rawPayload.DataSourceId)}</div>");
            sb.Append(CultureInfo.InvariantCulture,
                $"<pre style=\"margin:0;white-space:pre-wrap;font-size:12px;color:#334155;\">{Encode(rawPayload.RawJson)}</pre>");
        }

        sb.Append("</div>");
    }

    private static void AppendHtmlBulletSection(
        StringBuilder sb,
        string title,
        IReadOnlyList<string> items,
        string headingColor)
    {
        if (items.Count == 0)
        {
            return;
        }

        sb.Append(CultureInfo.InvariantCulture,
            $"<div style=\"margin-top:10px;\"><div style=\"font-size:12px;font-weight:700;text-transform:uppercase;color:{headingColor};margin-bottom:4px;\">{Encode(title)}</div><ul style=\"margin:0;padding-left:18px;font-size:13px;line-height:1.5;color:#334155;\">");

        foreach (var item in items)
        {
            sb.Append(CultureInfo.InvariantCulture, $"<li>{Encode(item)}</li>");
        }

        sb.Append("</ul></div>");
    }

    private static (string Background, string Foreground) GetSignalColors(string signal)
    {
        if (signal.Contains("Bullish", StringComparison.OrdinalIgnoreCase))
        {
            return ("#dcfce7", "#166534");
        }

        if (signal.Contains("Bearish", StringComparison.OrdinalIgnoreCase))
        {
            return ("#fee2e2", "#991b1b");
        }

        return ("#e2e8f0", "#334155");
    }

    private static string FormatSignedPercent(decimal value) =>
        value > 0
            ? $"+{value.ToString("F2", CultureInfo.InvariantCulture)}%"
            : $"{value.ToString("F2", CultureInfo.InvariantCulture)}%";

    private static string FormatSignedInt(int value) =>
        value > 0
            ? $"+{value.ToString(CultureInfo.InvariantCulture)}"
            : value.ToString(CultureInfo.InvariantCulture);

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
