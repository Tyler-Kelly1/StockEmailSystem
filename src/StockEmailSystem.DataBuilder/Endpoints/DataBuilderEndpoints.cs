using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using StockEmailSystem.DataBuilder.Aggregation;

namespace StockEmailSystem.DataBuilder.Endpoints;

public static class DataBuilderEndpoints
{
    public static IEndpointRouteBuilder MapDataBuilderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/databuilder/digests")
            .WithTags("DataBuilder");

        group.MapGet("/", GetAllDigests)
            .WithName("GetAllDigests")
            .WithSummary("Lists all pending and completed multi-ticker digest aggregations.");

        group.MapGet("/{correlationId:guid}", GetDigestByCorrelationId)
            .WithName("GetDigestByCorrelationId")
            .WithSummary("Gets the combined digest execution status and payload for a CorrelationId.");

        return app;
    }

    private static Ok<IReadOnlyList<DigestExecutionSnapshot>> GetAllDigests(IDigestExecutionStore executionStore) =>
        TypedResults.Ok(executionStore.GetAllSnapshots());

    private static Results<Ok<DigestExecutionSnapshot>, NotFound<ProblemDetails>> GetDigestByCorrelationId(
        Guid correlationId,
        IDigestExecutionStore executionStore)
    {
        var snapshot = executionStore.GetSnapshot(correlationId);
        if (snapshot is null)
        {
            return TypedResults.NotFound(new ProblemDetails
            {
                Title = "Digest Execution Not Found",
                Detail = $"No digest execution was found for CorrelationId '{correlationId}'.",
                Status = StatusCodes.Status404NotFound
            });
        }

        return TypedResults.Ok(snapshot);
    }
}
