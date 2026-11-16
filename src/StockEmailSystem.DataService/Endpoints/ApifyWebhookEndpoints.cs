using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.Ingestion;

namespace StockEmailSystem.DataService.Endpoints;

public static class ApifyWebhookEndpoints
{
    public static IEndpointRouteBuilder MapApifyWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/webhooks/apify")
            .WithTags("Apify WebHook");

        group.MapPost("/", HandleApifyWebhookAsync)
            .WithName("HandleApifyWebhook")
            .WithSummary("Receives the Apify actor run completion webhook, writes raw/combination reports to Data Source Cache, and signals DataBuilder.");

        group.MapGet("/pending", GetPendingRuns)
            .WithName("GetPendingApifyRuns")
            .WithSummary("Lists in-flight Apify runs currently awaiting a webhook callback.");

        return app;
    }

    private static async Task<Results<Ok<ApifyWebhookAckResponse>, NotFound<ProblemDetails>>> HandleApifyWebhookAsync(
        [FromBody] ApifyWebhookPayload payload,
        [FromQuery] Guid? correlationId,
        IApifyWebhookHandler webhookHandler,
        CancellationToken cancellationToken)
    {
        var result = await webhookHandler.HandleWebhookAsync(payload, correlationId, cancellationToken);
        if (!result.Matched)
        {
            return TypedResults.NotFound(new ProblemDetails
            {
                Title = "Pending Apify Run Not Found",
                Detail = $"No awaiting Apify run matched RunId '{payload.ResolvedRunId}' or CorrelationId '{correlationId ?? payload.CorrelationId}'.",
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

    private static Ok<IReadOnlyList<PendingApifyRunInfo>> GetPendingRuns(IApifyInFlightRunStore inFlightRunStore) =>
        TypedResults.Ok(inFlightRunStore.GetPendingRuns());
}

public sealed record ApifyWebhookAckResponse(
    bool Acknowledged,
    string? RunId,
    Guid? CorrelationId,
    string Status,
    int CorrelatedServiceCount);
