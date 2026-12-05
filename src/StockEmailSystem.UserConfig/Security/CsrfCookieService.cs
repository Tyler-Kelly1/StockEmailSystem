using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace StockEmailSystem.UserConfig.Security;

/// <summary>
/// Issues and rotates the JS-readable XSRF-TOKEN cookie paired with ASP.NET Core's HttpOnly antiforgery cookie.
/// Must be invoked on /api/auth/csrf, /api/auth/me, and every auth state transition (login, register, logout).
/// </summary>
public interface ICsrfCookieService
{
    void WriteTokenCookie(HttpContext httpContext);
}

public sealed class CsrfCookieService : ICsrfCookieService
{
    public const string XsrfCookieName = "XSRF-TOKEN";

    private readonly IAntiforgery _antiforgery;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public CsrfCookieService(
        IAntiforgery antiforgery,
        IHostEnvironment environment,
        IConfiguration configuration)
    {
        _antiforgery = antiforgery;
        _environment = environment;
        _configuration = configuration;
    }

    public void WriteTokenCookie(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var tokens = _antiforgery.GetAndStoreTokens(httpContext);
        if (string.IsNullOrWhiteSpace(tokens.RequestToken))
        {
            return;
        }

        var isDevOrTest = _environment.IsDevelopment() || _environment.IsEnvironment("test");
        var allowInsecureHttpCookies = isDevOrTest
            || _configuration.GetValue("WebApi:AllowInsecureHttpCookies", false);
        var requireSecure = !allowInsecureHttpCookies || httpContext.Request.IsHttps;

        httpContext.Response.Cookies.Append(
            XsrfCookieName,
            tokens.RequestToken,
            new CookieOptions
            {
                HttpOnly = false,
                SameSite = SameSiteMode.Lax,
                Secure = requireSecure,
                Path = "/",
                IsEssential = true
            });
    }
}
