using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;
using StockEmailSystem.Infrastructure;
using StockEmailSystem.Infrastructure.Hosting;
using StockEmailSystem.Infrastructure.Identity;
using StockEmailSystem.Infrastructure.Persistence;
using StockEmailSystem.UserConfig;

Log.Logger = HostBootstrapExtensions.CreateBootstrapLogger();

try
{
    // Least privilege: WebApi NEVER loads AWS SES credentials.
    DotEnvConfigurationLoader.LoadFromAncestorDirectory(includeSesCredentials: false);

    var builder = WebApplication.CreateBuilder(args);

    builder.Configuration.AddStockEmailConfiguration(builder.Environment, includeSesCredentials: false);
    builder.Services.AddStockEmailSerilog(builder.Configuration, "web-api-");

    var isDevOrTest = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("test");
    var allowInsecureHttpCookies = isDevOrTest
        || builder.Configuration.GetValue("WebApi:AllowInsecureHttpCookies", false);

    if (!isDevOrTest && allowInsecureHttpCookies)
    {
        Log.Warning(
            "WebApi:AllowInsecureHttpCookies is enabled in {Environment}. " +
            "Disable this flag immediately once HTTPS/TLS termination is configured.",
            builder.Environment.EnvironmentName);
    }

    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 2;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });

    builder.Services.AddProblemDetails();
    builder.Services.AddOpenApi();

    builder.Services.AddInfrastructureModule(builder.Configuration);

    // Persist ASP.NET Core Data Protection keys in PostgreSQL for multi-container horizontal scaling
    builder.Services
        .AddDataProtection()
        .SetApplicationName("StockEmailSystem")
        .PersistKeysToDbContext<StockEmailDbContext>();

    // ASP.NET Core Identity with HttpOnly sliding cookies and JSON 401/403 responses (zero 302 redirects)
    builder.Services
        .AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 8;
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireNonAlphanumeric = false;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.Lockout.AllowedForNewUsers = true;
        })
        .AddSignInManager()
        .AddEntityFrameworkStores<StockEmailDbContext>();

    builder.Services
        .AddAuthentication(IdentityConstants.ApplicationScheme)
        .AddIdentityCookies(cookieBuilder =>
        {
            cookieBuilder.ApplicationCookie?.Configure(options =>
            {
                options.Cookie.Name = ".StockEmailSystem.Auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = allowInsecureHttpCookies
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;
                options.SlidingExpiration = true;
                options.ExpireTimeSpan = TimeSpan.FromDays(7);

                options.Events.OnRedirectToLogin = async context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    context.Response.ContentType = "application/problem+json";
                    var problem = new ProblemDetails
                    {
                        Title = "Unauthorized",
                        Detail = "Authentication is required to access this resource.",
                        Status = StatusCodes.Status401Unauthorized
                    };
                    await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
                };

                options.Events.OnRedirectToAccessDenied = async context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/problem+json";
                    var problem = new ProblemDetails
                    {
                        Title = "Forbidden",
                        Detail = "You do not have permission to access this resource.",
                        Status = StatusCodes.Status403Forbidden
                    };
                    await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
                };
            });
        });

    builder.Services.AddAuthorization();

    builder.Services.AddAntiforgery(options =>
    {
        options.HeaderName = "X-XSRF-TOKEN";
        options.Cookie.Name = ".StockEmailSystem.Antiforgery";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = allowInsecureHttpCookies
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
    });

    builder.Services.AddUserConfigModule();

    var app = builder.Build();

    app.UseForwardedHeaders();
    app.UseExceptionHandler();
    app.UseSerilogRequestLogging();

    app.UseAuthentication();
    app.UseAuthorization();

    var migrateOnly = args.Any(a => string.Equals(a, "--migrate-only", StringComparison.OrdinalIgnoreCase))
        || app.Configuration.GetValue("Database:MigrateOnly", false);

    if (migrateOnly || app.Configuration.GetValue("Database:AutoMigrate", false))
    {
        using var migrationScope = app.Services.CreateScope();
        var dbContext = migrationScope.ServiceProvider.GetRequiredService<StockEmailDbContext>();
        await dbContext.Database.MigrateAsync();
        Log.Information("PostgreSQL EF Core migrations applied successfully.");

        if (migrateOnly)
        {
            return;
        }
    }

    if (isDevOrTest && app.Configuration.GetValue("WebApi:AutoSeedDevelopmentData", true))
    {
        using var scope = app.Services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<DevelopmentDataSeeder>();
        var devPassword = app.Configuration["WebApi:DevSeedPassword"]
            ?? app.Configuration["DEV_SEED_PASSWORD"];
        await seeder.SeedAsync(devPassword);
    }

    if (isDevOrTest)
    {
        app.MapOpenApi();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/openapi/v1.json", "StockEmailSystem WebApi v3");
            options.RoutePrefix = "swagger";
        });
    }

    // Strict /api/* prefix on all subscriber-facing WebApi endpoints
    app.MapGet("/api/health", (TimeProvider timeProvider) => TypedResults.Ok(new
    {
        Status = "Healthy",
        Service = "StockEmailSystem.WebApi",
        TimestampUtc = timeProvider.GetUtcNow()
    }))
    .AllowAnonymous()
    .WithTags("Health");

    app.MapUserConfigEndpoints();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "StockEmailSystem.WebApi terminated unexpectedly.");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program;
