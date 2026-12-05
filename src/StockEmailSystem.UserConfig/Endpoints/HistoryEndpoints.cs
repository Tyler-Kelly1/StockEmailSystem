using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.UserConfig.Contracts;
using StockEmailSystem.UserConfig.Security;

namespace StockEmailSystem.UserConfig.Endpoints;

public static class HistoryEndpoints
{
    public static IEndpointRouteBuilder MapHistoryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/history")
            .RequireAuthorization()
            .WithTags("Email History");

        group.MapGet("/", GetHistoryAsync)
            .WithName("GetEmailHistory")
            .WithSummary("Returns recent digest delivery metadata and aggregate stats for the authenticated subscriber.");

        return app;
    }

    private static async Task<IResult> GetHistoryAsync(
        HttpContext httpContext,
        [FromQuery] int? limit,
        IEmailQueueRepository emailQueueRepository,
        CancellationToken cancellationToken)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Unauthorized();
        }

        var page = await emailQueueRepository.GetUserHistoryAsync(
            userUuid,
            limit ?? 50,
            cancellationToken);

        var items = page.Items
            .Select(item => new EmailHistoryItemDto(
                QueueId: item.QueueId,
                JobId: item.JobId,
                EtDate: item.EtDate.ToString("yyyy-MM-dd"),
                TimeSlot: item.TimeSlot,
                Status: EmailQueueStatusValues.ToDatabaseValue(item.Status),
                RecipientEmail: item.RecipientEmail,
                Subject: item.Subject,
                ServiceCount: item.ServiceCount,
                IsDegraded: item.IsDegraded,
                SentAtUtc: item.SentAtUtc,
                CreatedAtUtc: item.CreatedAtUtc))
            .ToList();

        var response = new EmailHistoryResponseDto(
            Items: items,
            Stats: new EmailHistoryStatsDto(
                TotalSent: page.Summary.TotalSent,
                LastSentAtUtc: page.Summary.LastSentAtUtc));

        return TypedResults.Ok(response);
    }
}
