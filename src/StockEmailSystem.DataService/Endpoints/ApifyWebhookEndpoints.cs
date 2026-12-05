using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.Domain.Abstractions;

namespace StockEmailSystem.DataService.Endpoints;

public static class ApifyWebhookEndpoints
{
    public const string WebhookSecretHeaderName = "X-Apify-Webhook-Secret";

    public static IEndpointRouteBuilder MapApifyWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/webhooks/apify")
            .WithTags("Apify WebHook");

        group.MapPost("/", HandleApifyWebhookAsync)
            .WithName("HandleApifyWebhook")
            .WithSummary("Receives the Apify actor run completion webhook, validates X-Apify-Webhook-Secret, writes raw_data_cache READY, and resumes ready jobs via Hangfire.");

        group.MapGet("/pending", GetPendingRunsAsync)
            .WithName("GetPendingApifyRuns")
            .WithSummary("Lists durable in-flight Apify runs in PostgreSQL currently awaiting webhook completion.");

        return app;
    }

    public static bool IsWebhookSecretValid(string? providedSecret, string? expectedSecret, bool isProduction = false)
    {
        if (string.IsNullOrWhiteSpace(expectedSecret))
        {
            // Fail closed in Production if APIFY_WEBHOOK_SECRET is not configured; allow optional in Dev/Test.
            return !isProduction;
        }

        if (string.IsNullOrWhiteSpace(providedSecret))
        {
            return false;
        }

        var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(providedSecret.Trim()));
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expectedSecret.Trim()));
        return CryptographicOperations.FixedTimeEquals(providedHash, expectedHash);
    }

    private static async Task<Results<Ok<ApifyWebhookAckResponse>, UnauthorizedHttpResult, NotFound<ProblemDetails>>> HandleApifyWebhookAsync(
        HttpContext httpContext,
        [FromBody] ApifyWebhookPayload payload,
        [FromQuery] Guid? correlationId,
        IOptions<ApifyOptions> apifyOptions,
        IHostEnvironment hostEnvironment,
        IApifyWebhookHandler webhookHandler,
        CancellationToken cancellationToken)
    {
        var providedSecret = httpContext.Request.Headers[WebhookSecretHeaderName].FirstOrDefault();
        if (!IsWebhookSecretValid(providedSecret, apifyOptions.Value.WebhookSecret, hostEnvironment.IsProduction()))
        {
            return TypedResults.Unauthorized();
        }

        var result = await webhookHandler.HandleWebhookAsync(payload, correlationId, cancellationToken);
        if (!result.Matched)
        {
            return TypedResults.NotFound(new ProblemDetails
            {
                Title = "Pending Apify Run Not Found",
                Detail = $"No in-flight Apify run matched RunId '{payload.ResolvedRunId}'.",
                Status = StatusCodes.Status404NotFound
            });
        }

        return TypedResults.Ok(new ApifyWebhookAckResponse(
            Acknowledged: true,
            RunId: result.RunId,
            CorrelationId: result.CorrelationId,
            Status: result.Status,
            CorrelatedServiceCount: result.CorrelatedServiceCount));
    }

    private static async Task<Ok<IReadOnlyList<PendingWebhookRunDto>>> GetPendingRunsAsync(
        IWebhookRunStore webhookRunStore,
        CancellationToken cancellationToken)
    {
        var pending = await webhookRunStore.GetPendingRunsAsync(cancellationToken);
        var dtos = pending
            .Select(r => new PendingWebhookRunDto(
                r.RunId,
                r.DataSourceId,
                r.EtDate.ToString("yyyy-MM-dd"),
                r.TimeSlot,
                r.DefaultDatasetId,
                r.Status.ToString(),
                r.TimeoutAtUtc,
                r.CreatedAtUtc))
            .ToList();

        return TypedResults.Ok<IReadOnlyList<PendingWebhookRunDto>>(dtos);
    }
}

public sealed record ApifyWebhookAckResponse(
    bool Acknowledged,
    string? RunId,
    Guid? CorrelationId,
    string Status,
    int CorrelatedServiceCount);

public sealed record PendingWebhookRunDto(
    string RunId,
    string DataSourceId,
    string EtDate,
    string TimeSlot,
    string? DefaultDatasetId,
    string Status,
    DateTimeOffset TimeoutAtUtc,
    DateTimeOffset CreatedAtUtc);
