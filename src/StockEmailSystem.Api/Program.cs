using Hangfire;
using Hangfire.Dashboard;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Mvc;
using Serilog;
using Serilog.Events;
using StockEmailSystem.Api;
using StockEmailSystem.DataBuilder;
using StockEmailSystem.DataBuilder.Endpoints;
using StockEmailSystem.DataService;
using StockEmailSystem.DataService.Endpoints;
using StockEmailSystem.DBAccessor;
using StockEmailSystem.DBAccessor.Endpoints;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.EmailFactory;
using StockEmailSystem.Infrastructure;
using StockEmailSystem.Scheduler;
using StockEmailSystem.Scheduler.HangfireJobs;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    StockEmailSystem.Api.DotEnvConfigurationLoader.LoadFromAncestorDirectory();

    var builder = WebApplication.CreateBuilder(args);

    // Per Standards.md Rule #3: Load environment-specific settings from appsettings.test.json or appsettings.production.json,
    // then dynamically hydrate API keys, SES credentials, and optional connection overrides from .env
    var isProduction = builder.Environment.IsProduction();
    var envName = isProduction ? "production" : "test";
    builder.Configuration
        .AddJsonFile($"appsettings.{envName}.json", optional: true, reloadOnChange: true)
        .AddEnvironmentVariables();
    builder.Configuration.AddDotEnvMappedConfiguration(builder.Configuration, isProduction);

    // Configure Serilog (Console + rolling daily log file under logs/)
    builder.Services.AddSerilog((services, loggerConfig) => loggerConfig
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console(
            outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
        .WriteTo.File(
            path: Path.Combine(AppContext.BaseDirectory, "logs", "stock-email-.log"),
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 14,
            shared: true,
            outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}"));

    builder.Services.AddOpenApi();
    builder.Services.AddProblemDetails();

    // Register PostgreSQL EF Core DbContext, Repositories, in-memory IDataSourceCache & DBAccessor CRUD
    builder.Services.AddInfrastructureModule(builder.Configuration);
    builder.Services.AddDbAccessorModule();

    // Register Hangfire backed by PostgreSQL
    var postgresConnectionString = builder.Configuration.GetConnectionString("Postgres")
        ?? throw new InvalidOperationException("PostgreSQL connection string 'ConnectionStrings:Postgres' is required for Hangfire.");

    builder.Services.AddHangfire(config => config
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(opts => opts.UseNpgsqlConnection(postgresConnectionString)));

    builder.Services.AddHangfireServer(options =>
    {
        options.ServerName = "StockEmailSystem-Worker";
    });

    // Register consolidated V2 modular monolith pipeline services
    builder.Services.AddDataServiceModule(builder.Configuration);
    builder.Services.AddDataBuilderModule();
    builder.Services.AddEmailFactoryModule(builder.Configuration);
    builder.Services.AddSchedulerModule();

    var app = builder.Build();

    app.UseExceptionHandler();
    app.UseSerilogRequestLogging();

    // Main launch point: Hangfire Dashboard (/hangfire)
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        DashboardTitle = "StockEmailSystem V2 — Hangfire Scheduler",
        Authorization = [new LocalRequestsOnlyAuthorizationFilter()]
    });

    // Register:
    // 1. Recurring 30-minute ET dispatcher scanning users_jobs every :00 and :30 in America/New_York
    // 2. Single manual current-slot Hangfire Dashboard job (Cron.Never) for immediate Dashboard testing
    using (var scope = app.Services.CreateScope())
    {
        var recurringJobManager = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();

        // Clean up legacy V1 recurring job if upgrading from an existing Hangfire schema
        recurringJobManager.RemoveIfExists("run-all-user-schedules");

        recurringJobManager.AddOrUpdate<IRunTimeSlotSchedulesJob>(
            RunTimeSlotSchedulesJob.RecurringDispatcherJobId,
            job => job.ExecuteCurrentEasternSlotAsync(CancellationToken.None),
            "0,30 * * * *",
            new RecurringJobOptions { TimeZone = EasternTimeHelper.EasternTimeZone });

        recurringJobManager.AddOrUpdate<IRunTimeSlotSchedulesJob>(
            RunTimeSlotSchedulesJob.ManualCurrentSlotJobId,
            job => job.ExecuteCurrentEasternSlotAsync(CancellationToken.None),
            Cron.Never,
            new RecurringJobOptions { TimeZone = EasternTimeHelper.EasternTimeZone });
    }

    // Expose OpenAPI spec (/openapi/v1.json) and Swagger UI (/swagger)
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "StockEmailSystem API v2");
        options.RoutePrefix = "swagger";
    });

    // Redirect root "/" directly to Hangfire Dashboard
    app.MapGet("/", () => Results.Redirect("/hangfire"))
        .ExcludeFromDescription();

    // Parameterized Swagger/API endpoints for Run-Now 30-minute ET slots
    var jobsGroup = app.MapGroup("/api/jobs")
        .WithTags("Hangfire Jobs");

    jobsGroup.MapGet("/slots", (TimeProvider timeProvider) =>
    {
        var (etDate, currentSlot) = TriggerTimeSlot.FromUtcTimestamp(timeProvider.GetUtcNow());
        return TypedResults.Ok(new
        {
            EtDate = etDate.ToString("yyyy-MM-dd"),
            CurrentEtSlot = currentSlot.Value,
            ValidSlots = TriggerTimeSlot.AllSlots.Select(s => s.Value).ToList()
        });
    })
    .WithName("GetAvailableEtSlots")
    .WithSummary("Lists all 48 valid 24-hour ET 30-minute slots (00:00–23:30) and the active ET slot.");

    jobsGroup.MapPost("/run-slot/{slot}", (string slot, IBackgroundJobClient backgroundJobClient) =>
    {
        var parsed = TriggerTimeSlot.Create(slot);
        if (parsed.IsFailure)
        {
            return Results.BadRequest(new ProblemDetails
            {
                Title = "Invalid ET Time Slot",
                Detail = parsed.Error,
                Status = StatusCodes.Status400BadRequest
            });
        }

        var canonicalSlot = parsed.Value.Value;
        var jobId = backgroundJobClient.Enqueue<IRunTimeSlotSchedulesJob>(
            job => job.ExecuteSlotAsync(canonicalSlot, CancellationToken.None));

        return Results.Accepted($"/hangfire/jobs/details/{jobId}", new
        {
            HangfireJobId = jobId,
            TimeSlotEt = canonicalSlot
        });
    })
    .WithName("RunEtTimeSlotNow")
    .WithSummary("Enqueues a Run-Now Hangfire job for any valid 24-hour ET 30-minute slot (e.g., 08:00, 08:30).");

    jobsGroup.MapPost("/run-current-slot", (IBackgroundJobClient backgroundJobClient, TimeProvider timeProvider) =>
    {
        var (etDate, currentSlot) = TriggerTimeSlot.FromUtcTimestamp(timeProvider.GetUtcNow());
        var jobId = backgroundJobClient.Enqueue<IRunTimeSlotSchedulesJob>(
            job => job.ExecuteCurrentEasternSlotAsync(CancellationToken.None));

        return TypedResults.Accepted($"/hangfire/jobs/details/{jobId}", new
        {
            HangfireJobId = jobId,
            EtDate = etDate.ToString("yyyy-MM-dd"),
            TimeSlotEt = currentSlot.Value
        });
    })
    .WithName("RunCurrentEtSlotNow")
    .WithSummary("Enqueues the current 30-minute ET slot dispatcher immediately in Hangfire.");

    app.MapApifyWebhookEndpoints();
    app.MapDataBuilderEndpoints();
    app.MapDbAccessorEndpoints();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "StockEmailSystem.Api terminated unexpectedly.");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program;
