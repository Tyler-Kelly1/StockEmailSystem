using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using StockEmailSystem.DBAccessor.Contracts;
using StockEmailSystem.DBAccessor.Services;

namespace StockEmailSystem.DBAccessor.Endpoints;

public static class DbAccessorEndpoints
{
    public static IEndpointRouteBuilder MapDbAccessorEndpoints(this IEndpointRouteBuilder app)
    {
        var root = app.MapGroup("/api/db-accessor")
            .WithTags("DBAccessor");

        // Users
        var users = root.MapGroup("/users");
        users.MapGet("/", GetAllUsersAsync).WithName("DbAccessor_GetAllUsers");
        users.MapGet("/{uuid:guid}", GetUserByUuidAsync).WithName("DbAccessor_GetUserByUuid");
        users.MapPost("/", CreateUserAsync).WithName("DbAccessor_CreateUser");
        users.MapPut("/{uuid:guid}", UpdateUserAsync).WithName("DbAccessor_UpdateUser");
        users.MapDelete("/{uuid:guid}", DeleteUserAsync).WithName("DbAccessor_DeleteUser");

        // User Jobs (users_jobs)
        users.MapGet("/{uuid:guid}/jobs", GetUserJobsAsync).WithName("DbAccessor_GetUserJobs");
        users.MapPost("/{uuid:guid}/jobs", CreateUserJobAsync).WithName("DbAccessor_CreateUserJob");
        users.MapPut("/{uuid:guid}/jobs/{jobId:guid}", UpdateUserJobAsync).WithName("DbAccessor_UpdateUserJob");
        users.MapDelete("/{uuid:guid}/jobs/{jobId:guid}", DeleteUserJobAsync).WithName("DbAccessor_DeleteUserJob");

        // Selected Services (user_selected_services) - Note: internal "services" catalog is intentionally NOT exposed
        users.MapGet("/{uuid:guid}/jobs/{jobId:guid}/services", GetSelectedServicesAsync).WithName("DbAccessor_GetSelectedServices");
        users.MapPost("/{uuid:guid}/jobs/{jobId:guid}/services", AddSelectedServiceAsync).WithName("DbAccessor_AddSelectedService");
        users.MapDelete("/{uuid:guid}/jobs/{jobId:guid}/services/{service}", DeleteSelectedServiceAsync).WithName("DbAccessor_DeleteSelectedService");

        // Selected Sources (user_selected_sources) with legal-source validation
        users.MapGet("/{uuid:guid}/jobs/{jobId:guid}/services/{service}/sources", GetSelectedSourcesAsync).WithName("DbAccessor_GetSelectedSources");
        users.MapPost("/{uuid:guid}/jobs/{jobId:guid}/services/{service}/sources", AddSelectedSourceAsync).WithName("DbAccessor_AddSelectedSource");
        users.MapDelete("/{uuid:guid}/jobs/{jobId:guid}/services/{service}/sources/{dataSource}", DeleteSelectedSourceAsync).WithName("DbAccessor_DeleteSelectedSource");

        // Read-only datasources list (internal costPerRequest omitted)
        root.MapGet("/datasources", GetDataSourcesAsync)
            .WithName("DbAccessor_GetDataSources")
            .WithSummary("Lists available data source identifiers.");

        return app;
    }

    private static async Task<Ok<IReadOnlyList<UserDto>>> GetAllUsersAsync(
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await dbAccessor.GetAllUsersAsync(cancellationToken));

    private static async Task<Results<Ok<UserDto>, NotFound<ProblemDetails>>> GetUserByUuidAsync(
        Guid uuid,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken)
    {
        var user = await dbAccessor.GetUserByUuidAsync(uuid, cancellationToken);
        return user is null
            ? TypedResults.NotFound(NotFoundProblem("User Not Found", $"No user with uuid '{uuid}' was found."))
            : TypedResults.Ok(user);
    }

    private static async Task<Results<Created<UserDto>, BadRequest<ProblemDetails>>> CreateUserAsync(
        [FromBody] CreateUserRequest request,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken)
    {
        var result = await dbAccessor.CreateUserAsync(request, cancellationToken);
        return result.IsFailure
            ? TypedResults.BadRequest(ValidationProblem(result.Error!))
            : TypedResults.Created($"/api/db-accessor/users/{result.Value.Uuid}", result.Value);
    }

    private static async Task<Results<Ok<UserDto>, NotFound<ProblemDetails>, BadRequest<ProblemDetails>>> UpdateUserAsync(
        Guid uuid,
        [FromBody] UpdateUserRequest request,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken)
    {
        var result = await dbAccessor.UpdateUserAsync(uuid, request, cancellationToken);
        if (result.IsFailure)
        {
            return TypedResults.BadRequest(ValidationProblem(result.Error!));
        }

        return result.Value is null
            ? TypedResults.NotFound(NotFoundProblem("User Not Found", $"No user with uuid '{uuid}' was found."))
            : TypedResults.Ok(result.Value);
    }

    private static async Task<Results<NoContent, NotFound<ProblemDetails>>> DeleteUserAsync(
        Guid uuid,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken) =>
        await dbAccessor.DeleteUserAsync(uuid, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound(NotFoundProblem("User Not Found", $"No user with uuid '{uuid}' was found."));

    private static async Task<Results<Ok<IReadOnlyList<UserJobDto>>, NotFound<ProblemDetails>>> GetUserJobsAsync(
        Guid uuid,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken)
    {
        var jobs = await dbAccessor.GetUserJobsAsync(uuid, cancellationToken);
        return jobs is null
            ? TypedResults.NotFound(NotFoundProblem("User Not Found", $"No user with uuid '{uuid}' was found."))
            : TypedResults.Ok(jobs);
    }

    private static async Task<Results<Created<UserJobDto>, NotFound<ProblemDetails>, BadRequest<ProblemDetails>>> CreateUserJobAsync(
        Guid uuid,
        [FromBody] CreateUserJobRequest request,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken)
    {
        var result = await dbAccessor.CreateUserJobAsync(uuid, request, cancellationToken);
        if (result.IsFailure)
        {
            return TypedResults.BadRequest(ValidationProblem(result.Error!));
        }

        return result.Value is null
            ? TypedResults.NotFound(NotFoundProblem("User Not Found", $"No user with uuid '{uuid}' was found."))
            : TypedResults.Created($"/api/db-accessor/users/{uuid}/jobs/{result.Value.JobId}", result.Value);
    }

    private static async Task<Results<Ok<UserJobDto>, NotFound<ProblemDetails>, BadRequest<ProblemDetails>>> UpdateUserJobAsync(
        Guid uuid,
        Guid jobId,
        [FromBody] UpdateUserJobRequest request,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken)
    {
        var result = await dbAccessor.UpdateUserJobAsync(uuid, jobId, request, cancellationToken);
        if (result.IsFailure)
        {
            return TypedResults.BadRequest(ValidationProblem(result.Error!));
        }

        return result.Value is null
            ? TypedResults.NotFound(NotFoundProblem("User Job Not Found", $"No job '{jobId}' was found for user '{uuid}'."))
            : TypedResults.Ok(result.Value);
    }

    private static async Task<Results<NoContent, NotFound<ProblemDetails>>> DeleteUserJobAsync(
        Guid uuid,
        Guid jobId,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken) =>
        await dbAccessor.DeleteUserJobAsync(uuid, jobId, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound(NotFoundProblem("User Job Not Found", $"No job '{jobId}' was found for user '{uuid}'."));

    private static async Task<Results<Ok<IReadOnlyList<UserSelectedServiceDto>>, NotFound<ProblemDetails>>> GetSelectedServicesAsync(
        Guid uuid,
        Guid jobId,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken)
    {
        var services = await dbAccessor.GetSelectedServicesAsync(uuid, jobId, cancellationToken);
        return services is null
            ? TypedResults.NotFound(NotFoundProblem("User Job Not Found", $"No job '{jobId}' was found for user '{uuid}'."))
            : TypedResults.Ok(services);
    }

    private static async Task<Results<Created<UserSelectedServiceDto>, NotFound<ProblemDetails>, BadRequest<ProblemDetails>>> AddSelectedServiceAsync(
        Guid uuid,
        Guid jobId,
        [FromBody] AddSelectedServiceRequest request,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken)
    {
        var result = await dbAccessor.AddSelectedServiceAsync(uuid, jobId, request, cancellationToken);
        if (result.IsFailure)
        {
            return TypedResults.BadRequest(ValidationProblem(result.Error!));
        }

        return result.Value is null
            ? TypedResults.NotFound(NotFoundProblem("User Job Not Found", $"No job '{jobId}' was found for user '{uuid}'."))
            : TypedResults.Created($"/api/db-accessor/users/{uuid}/jobs/{jobId}/services/{result.Value.Service}", result.Value);
    }

    private static async Task<Results<NoContent, NotFound<ProblemDetails>>> DeleteSelectedServiceAsync(
        Guid uuid,
        Guid jobId,
        string service,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken) =>
        await dbAccessor.DeleteSelectedServiceAsync(uuid, jobId, service, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound(NotFoundProblem("Selected Service Not Found", $"Service '{service}' was not found on job '{jobId}'."));

    private static async Task<Results<Ok<IReadOnlyList<UserSelectedSourceDto>>, NotFound<ProblemDetails>>> GetSelectedSourcesAsync(
        Guid uuid,
        Guid jobId,
        string service,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken)
    {
        var sources = await dbAccessor.GetSelectedSourcesAsync(uuid, jobId, service, cancellationToken);
        return sources is null
            ? TypedResults.NotFound(NotFoundProblem("Selected Service Not Found", $"Service '{service}' was not found on job '{jobId}'."))
            : TypedResults.Ok(sources);
    }

    private static async Task<Results<Created<UserSelectedSourceDto>, NotFound<ProblemDetails>, BadRequest<ProblemDetails>>> AddSelectedSourceAsync(
        Guid uuid,
        Guid jobId,
        string service,
        [FromBody] AddSelectedSourceRequest request,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken)
    {
        var result = await dbAccessor.AddSelectedSourceAsync(uuid, jobId, service, request, cancellationToken);
        if (result.IsFailure)
        {
            return TypedResults.BadRequest(ValidationProblem(result.Error!));
        }

        return result.Value is null
            ? TypedResults.NotFound(NotFoundProblem("Selected Service Not Found", $"Service '{service}' was not found on job '{jobId}'."))
            : TypedResults.Created($"/api/db-accessor/users/{uuid}/jobs/{jobId}/services/{service}/sources/{result.Value.DataSource}", result.Value);
    }

    private static async Task<Results<NoContent, NotFound<ProblemDetails>>> DeleteSelectedSourceAsync(
        Guid uuid,
        Guid jobId,
        string service,
        string dataSource,
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken) =>
        await dbAccessor.DeleteSelectedSourceAsync(uuid, jobId, service, dataSource, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound(NotFoundProblem("Selected Source Not Found", $"Source '{dataSource}' was not found for '{service}' on job '{jobId}'."));

    private static async Task<Ok<IReadOnlyList<DataSourceSummaryDto>>> GetDataSourcesAsync(
        IDbAccessorService dbAccessor,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await dbAccessor.GetAvailableDataSourcesAsync(cancellationToken));

    private static ProblemDetails NotFoundProblem(string title, string detail) =>
        new()
        {
            Title = title,
            Detail = detail,
            Status = StatusCodes.Status404NotFound
        };

    private static ProblemDetails ValidationProblem(string detail) =>
        new()
        {
            Title = "Validation Failed",
            Detail = detail,
            Status = StatusCodes.Status400BadRequest
        };
}
