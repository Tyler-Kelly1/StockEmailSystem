using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.UserConfig.Contracts;

namespace StockEmailSystem.UserConfig.Endpoints;

public static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/catalog")
            .RequireAuthorization()
            .WithTags("Catalog");

        group.MapGet("/services", GetPublicServicesAsync)
            .WithName("GetPublicCatalogServices")
            .WithSummary("Lists subscriber-facing services (including retired services so saved jobs render gracefully).");

        group.MapGet("/datasources", GetPublicDataSourcesAsync)
            .WithName("GetPublicCatalogDataSources")
            .WithSummary("Lists subscriber-facing data sources without exposing internal pricing fields.");

        group.MapGet("/compatibility", GetCompatibilityMapAsync)
            .WithName("GetCatalogCompatibilityMap")
            .WithSummary("Returns the service-to-legal-datasources compatibility map.");

        group.MapGet("/slots", GetValidSlots)
            .WithName("GetValidEtSlots")
            .WithSummary("Returns all 48 valid 30-minute ET trigger time slots (00:00–23:30).");

        return app;
    }

    private static async Task<IResult> GetPublicServicesAsync(
        IPublicCatalogRepository catalogRepository,
        CancellationToken cancellationToken)
    {
        var services = await catalogRepository.GetPublicServicesAsync(cancellationToken);
        var dtos = services
            .Select(s => new PublicServiceDto(
                Service: s.Service,
                DisplayName: s.DisplayName,
                Description: s.Description,
                Category: s.Category,
                SortOrder: s.SortOrder,
                IsActive: s.IsActive))
            .ToList();

        return TypedResults.Ok<IReadOnlyList<PublicServiceDto>>(dtos);
    }

    private static async Task<IResult> GetPublicDataSourcesAsync(
        IPublicCatalogRepository catalogRepository,
        CancellationToken cancellationToken)
    {
        var dataSources = await catalogRepository.GetPublicDataSourcesAsync(cancellationToken);
        var dtos = dataSources
            .Select(d => new PublicDataSourceDto(
                DataSource: d.DataSource,
                DisplayName: d.DisplayName,
                Description: d.Description,
                BadgeLabel: d.BadgeLabel,
                SortOrder: d.SortOrder,
                IsActive: d.IsActive))
            .ToList();

        return TypedResults.Ok<IReadOnlyList<PublicDataSourceDto>>(dtos);
    }

    private static async Task<IResult> GetCompatibilityMapAsync(
        IPublicCatalogRepository catalogRepository,
        CancellationToken cancellationToken)
    {
        var map = await catalogRepository.GetCompatibilityMapAsync(cancellationToken);
        return TypedResults.Ok(map);
    }

    private static IResult GetValidSlots() =>
        TypedResults.Ok(new ValidSlotsResponse(
            TriggerTimeSlot.AllSlots.Select(s => s.Value).ToList()));
}
