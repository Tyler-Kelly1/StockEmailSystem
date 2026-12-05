using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using StockEmailSystem.UserConfig.Contracts;
using StockEmailSystem.UserConfig.Security;
using StockEmailSystem.UserConfig.Services;

namespace StockEmailSystem.UserConfig.Endpoints;

public static class DigestEndpoints
{
    public static IEndpointRouteBuilder MapDigestEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/digest")
            .RequireAuthorization()
            .WithTags("Digest Jobs");

        group.MapGet("/jobs", GetJobsAsync)
            .WithName("GetDigestJobs");

        group.MapPost("/jobs", CreateJobAsync)
            .AddEndpointFilter<DualCsrfEndpointFilter>()
            .WithName("CreateDigestJob");

        group.MapPut("/jobs/{jobId:guid}", ConfirmSaveJobAsync)
            .AddEndpointFilter<DualCsrfEndpointFilter>()
            .WithName("ConfirmSaveDigestJob")
            .WithSummary("Atomic batch Confirm save replacing job settings, ordered services, and legal sources in one Postgres transaction.");

        group.MapPatch("/jobs/{jobId:guid}/order", UpdateServiceOrderAsync)
            .AddEndpointFilter<DualCsrfEndpointFilter>()
            .WithName("UpdateDigestServiceOrder")
            .WithSummary("Immediate drag-and-drop service display_order save.");

        group.MapDelete("/jobs/{jobId:guid}", DeleteJobAsync)
            .AddEndpointFilter<DualCsrfEndpointFilter>()
            .WithName("DeleteDigestJob");

        return app;
    }

    private static async Task<IResult> GetJobsAsync(
        HttpContext httpContext,
        IJobFactoryService jobFactoryService,
        CancellationToken cancellationToken)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Unauthorized();
        }

        var jobs = await jobFactoryService.GetJobsForUserAsync(userUuid, cancellationToken);
        return TypedResults.Ok(jobs);
    }

    private static async Task<IResult> CreateJobAsync(
        HttpContext httpContext,
        [FromBody] CreateDigestJobRequest request,
        IJobFactoryService jobFactoryService,
        CancellationToken cancellationToken)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Unauthorized();
        }

        var outcome = await jobFactoryService.CreateJobAsync(userUuid, request, cancellationToken);
        return outcome.IsSuccess
            ? TypedResults.Created($"/api/digest/jobs/{outcome.Value!.JobId}", outcome.Value)
            : ToErrorResult(outcome);
    }

    private static async Task<IResult> ConfirmSaveJobAsync(
        HttpContext httpContext,
        Guid jobId,
        [FromBody] UpdateDigestJobRequest request,
        IJobFactoryService jobFactoryService,
        CancellationToken cancellationToken)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Unauthorized();
        }

        var outcome = await jobFactoryService.ConfirmSaveJobAsync(userUuid, jobId, request, cancellationToken);
        return outcome.IsSuccess
            ? TypedResults.Ok(outcome.Value)
            : ToErrorResult(outcome);
    }

    private static async Task<IResult> UpdateServiceOrderAsync(
        HttpContext httpContext,
        Guid jobId,
        [FromBody] UpdateServiceOrderRequest request,
        IJobFactoryService jobFactoryService,
        CancellationToken cancellationToken)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Unauthorized();
        }

        var outcome = await jobFactoryService.UpdateServiceOrderAsync(userUuid, jobId, request, cancellationToken);
        return outcome.IsSuccess
            ? TypedResults.Ok(outcome.Value)
            : ToErrorResult(outcome);
    }

    private static async Task<IResult> DeleteJobAsync(
        HttpContext httpContext,
        Guid jobId,
        IJobFactoryService jobFactoryService,
        CancellationToken cancellationToken)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Unauthorized();
        }

        var outcome = await jobFactoryService.DeleteJobAsync(userUuid, jobId, cancellationToken);
        return outcome.IsSuccess
            ? TypedResults.NoContent()
            : ToErrorResult(outcome);
    }

    private static IResult ToErrorResult<T>(JobFactoryOutcome<T> outcome) =>
        outcome.ErrorKind switch
        {
            JobFactoryErrorKind.NotFound => TypedResults.Problem(new ProblemDetails
            {
                Title = "Not Found",
                Detail = outcome.ErrorMessage,
                Status = StatusCodes.Status404NotFound
            }),
            _ => TypedResults.Problem(new ProblemDetails
            {
                Title = "Validation Error",
                Detail = outcome.ErrorMessage,
                Status = StatusCodes.Status400BadRequest
            })
        };
}
