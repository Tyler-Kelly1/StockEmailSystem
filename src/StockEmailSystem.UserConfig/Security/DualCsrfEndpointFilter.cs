using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace StockEmailSystem.UserConfig.Security;

/// <summary>
/// Dual CSRF endpoint filter enforcing BOTH:
/// 1. Custom header check: X-CSRF: 1 OR X-Requested-With: XMLHttpRequest
/// 2. ASP.NET Core IAntiforgery validation of X-XSRF-TOKEN against the antiforgery cookie.
/// Applied to all mutating /api/* endpoints (POST, PUT, PATCH, DELETE).
/// </summary>
public sealed class DualCsrfEndpointFilter : IEndpointFilter
{
    public const string CsrfHeaderName = "X-CSRF";
    public const string RequestedWithHeaderName = "X-Requested-With";
    public const string ExpectedCsrfHeaderValue = "1";
    public const string ExpectedRequestedWithValue = "XMLHttpRequest";

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        var method = httpContext.Request.Method;

        if (!IsMutatingMethod(method))
        {
            return await next(context);
        }

        if (!HasValidCustomHeader(httpContext.Request.Headers))
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "CSRF Validation Failed",
                Detail = "Missing required custom CSRF header (X-CSRF: 1 or X-Requested-With: XMLHttpRequest).",
                Status = StatusCodes.Status403Forbidden
            });
        }

        var antiforgery = httpContext.RequestServices.GetRequiredService<IAntiforgery>();
        try
        {
            await antiforgery.ValidateRequestAsync(httpContext);
        }
        catch (AntiforgeryValidationException)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "CSRF Validation Failed",
                Detail = "Invalid or missing X-XSRF-TOKEN antiforgery token.",
                Status = StatusCodes.Status403Forbidden
            });
        }

        return await next(context);
    }

    public static bool HasValidCustomHeader(IHeaderDictionary headers)
    {
        var csrfHeader = headers[CsrfHeaderName].FirstOrDefault()?.Trim();
        if (string.Equals(csrfHeader, ExpectedCsrfHeaderValue, StringComparison.Ordinal))
        {
            return true;
        }

        var requestedWith = headers[RequestedWithHeaderName].FirstOrDefault()?.Trim();
        return string.Equals(requestedWith, ExpectedRequestedWithValue, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsMutatingMethod(string method) =>
        HttpMethods.IsPost(method) ||
        HttpMethods.IsPut(method) ||
        HttpMethods.IsPatch(method) ||
        HttpMethods.IsDelete(method);
}
