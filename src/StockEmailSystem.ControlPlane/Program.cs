using Hangfire;
using Hangfire.Dashboard;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;
using StockEmailSystem.ControlPlane;
using StockEmailSystem.DataService;
using StockEmailSystem.DataService.Endpoints;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.EmailDelivery;
using StockEmailSystem.EmailFactory;
using StockEmailSystem.Infrastructure;
using StockEmailSystem.Infrastructure.Hosting;
using StockEmailSystem.Infrastructure.Persistence;
using StockEmailSystem.Scheduler;
using StockEmailSystem.Scheduler.HangfireJobs;

Log.Logger = HostBootstrapExtensions.CreateBootstrapLogger();

try
{
    // ControlPlane is the ONLY host authorized to load AWS SES credentials (least privilege).
    DotEnvConfigurationLoader.LoadFromAncestorDirectory(includeSesCredentials: true);

    var builder = WebApplication.CreateBuilder(args);

    builder.Configuration.AddStockEmailConfiguration(builder.Environment, includeSesCredentials: true);
    builder.Services.AddStockEmailSerilog(builder.Configuration, "control-plane-");

    builder.Services.AddOpenApi();
    builder.Services.AddProblemDetails();

    builder.Services.AddInfrastructureModule(builder.Configuration);
    builder.Services.AddEmailFactoryRenderingModule(builder.Configuration);
    builder.Services.AddDataServiceModule(builder.Configuration, registerPollingFallback: true);
    builder.Services.AddEmailDeliveryModule(builder.Configuration);
    builder.Services.AddSchedulerModule(builder.Configuration);

    var postgresConnectionString = builder.Configuration.GetConnectionString("Postgres")
        ?? throw new InvalidOperationException(
            "PostgreSQL connection string 'ConnectionStrings:Postgres' is required for ControlPlane.");

    builder.Services.AddHangfire(config => config
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(opts => opts.UseNpgsqlConnection(postgresConnectionString)));

    builder.Services.AddHangfireServer(options =>
    {
        options.ServerName = $"StockEmailSystem-ControlPlane-{Environment.MachineName}";
        options.Queues = [JobQueueNames.ControlPlane];
        options.WorkerCount = Math.Clamp(builder.Configuration.GetValue("ControlPlane:WorkerCount", 4), 1, 32);
    });

    var app = builder.Build();

    if (app.Configuration.GetValue("Database:AutoMigrate", false))
    {
        using var migrationScope = app.Services.CreateScope();
        var dbContext = migrationScope.ServiceProvider.GetRequiredService<StockEmailDbContext>();
        await dbContext.Database.MigrateAsync();
    }

    app.UseExceptionHandler();
    app.UseSerilogRequestLogging();

    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        DashboardTitle = "StockEmailSystem V3 — Control Plane",
        Authorization = [new PrivateNetworkDashboardAuthorizationFilter()]
    });

    // Register all 4 V3 recurring Control-Plane jobs
    using (var scope = app.Services.CreateScope())
    {
        var recurringJobs = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();

        // Remove legacy V1/V2 recurring job IDs if upgrading an existing Hangfire schema
        recurringJobs.RemoveIfExists("run-all-user-schedules");
        recurringJobs.RemoveIfExists("scan-et-30min-schedules");
        recurringJobs.RemoveIfExists("run-current-et-slot");

        // 1. T-15m ET "Start Jobs" fan-out onto queue "job-workers"
        recurringJobs.AddOrUpdate<IStartSlotJobsJob>(
            StartSlotJobsJob.RecurringJobId,
            JobQueueNames.ControlPlane,
            job => job.ExecuteUpcomingEasternSlotAsync(CancellationToken.None),
            "15,45 * * * *",
            new RecurringJobOptions { TimeZone = EasternTimeHelper.EasternTimeZone });

        // 2. Exact :00/:30 ET "Release Job(s) by ID" Release Gate -> Amazon SES v2
        recurringJobs.AddOrUpdate<IReleaseSlotEmailsJob>(
            ReleaseSlotEmailsJob.RecurringJobId,
            JobQueueNames.ControlPlane,
            job => job.ReleaseCurrentEasternSlotAsync(CancellationToken.None),
            "0,30 * * * *",
            new RecurringJobOptions { TimeZone = EasternTimeHelper.EasternTimeZone });

        // 3. Cache Control .NET batched TTL pruning, lease reclaim, and 14-day SENT MIME cleanup
        recurringJobs.AddOrUpdate<ICacheClearerJob>(
            CacheClearerJob.RecurringJobId,
            JobQueueNames.ControlPlane,
            job => job.ExecuteAsync(CancellationToken.None),
            "*/10 * * * *",
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

        // 4. Durable Webhook Timeout Reaper (1-min rescue poll / graceful degradation)
        recurringJobs.AddOrUpdate<IWebhookTimeoutReaperJob>(
            WebhookTimeoutReaperJob.RecurringJobId,
            JobQueueNames.ControlPlane,
            job => job.ExecuteAsync(CancellationToken.None),
            "* * * * *",
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

        // 5. Manual Run-Now Dashboard trigger for the default 08:00 ET slot (Cron.Never, releases immediately)
        recurringJobs.AddOrUpdate<IStartSlotJobsJob>(
            "manual-run-slot-08-00-et-now",
            JobQueueNames.ControlPlane,
            job => job.ExecuteSlotAsync("08:00", true, CancellationToken.None),
            Cron.Never,
            new RecurringJobOptions { TimeZone = EasternTimeHelper.EasternTimeZone });
    }

    if (!app.Environment.IsProduction())
    {
        app.MapOpenApi();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/openapi/v1.json", "StockEmailSystem ControlPlane API v3");
            options.RoutePrefix = "swagger";
        });
    }

    app.MapGet("/", () => Results.Redirect("/hangfire"))
        .ExcludeFromDescription();

    app.MapGet("/health", (TimeProvider timeProvider) => TypedResults.Ok(new
    {
        Status = "Healthy",
        Service = "StockEmailSystem.ControlPlane",
        TimestampUtc = timeProvider.GetUtcNow()
    }))
    .WithTags("Health");

    // Operator / testing Run-Now endpoints (isolated from public WebApi)
    var opsJobs = app.MapGroup("/api/ops/jobs")
        .WithTags("ControlPlane Operations");

    opsJobs.MapGet("/slots", (TimeProvider timeProvider) =>
    {
        var (etDate, currentSlot) = TriggerTimeSlot.FromUtcTimestamp(timeProvider.GetUtcNow());
        return TypedResults.Ok(new
        {
            EtDate = etDate.ToString("yyyy-MM-dd"),
            CurrentEtSlot = currentSlot.Value,
            ValidSlots = TriggerTimeSlot.AllSlots.Select(s => s.Value).ToList()
        });
    })
    .WithName("GetOpsEtSlots")
    .WithSummary("Lists all 48 valid 24-hour ET 30-minute slots (00:00–23:30) and the active ET slot.");

    opsJobs.MapPost("/run-slot/{slot}", (
        string slot,
        [FromQuery] bool? releaseImmediately,
        IBackgroundJobClient backgroundJobClient) =>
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
        var immediate = releaseImmediately ?? true;
        var hangfireJobId = backgroundJobClient.Enqueue<IStartSlotJobsJob>(
            JobQueueNames.ControlPlane,
            job => job.ExecuteSlotAsync(canonicalSlot, immediate, CancellationToken.None));

        return Results.Accepted($"/hangfire/jobs/details/{hangfireJobId}", new
        {
            HangfireJobId = hangfireJobId,
            TimeSlotEt = canonicalSlot,
            ReleaseImmediately = immediate
        });
    })
    .WithName("RunOpsEtTimeSlotNow")
    .WithSummary("Enqueues a Run-Now StartSlotJobs fan-out for any valid 24-hour ET 30-minute slot.");

    opsJobs.MapPost("/run-current-slot", (
        [FromQuery] bool? releaseImmediately,
        IBackgroundJobClient backgroundJobClient,
        TimeProvider timeProvider) =>
    {
        var (etDate, currentSlot) = TriggerTimeSlot.FromUtcTimestamp(timeProvider.GetUtcNow());
        var immediate = releaseImmediately ?? true;
        var hangfireJobId = backgroundJobClient.Enqueue<IStartSlotJobsJob>(
            JobQueueNames.ControlPlane,
            job => job.ExecuteSlotAsync(currentSlot.Value, immediate, CancellationToken.None));

        return TypedResults.Accepted($"/hangfire/jobs/details/{hangfireJobId}", new
        {
            HangfireJobId = hangfireJobId,
            EtDate = etDate.ToString("yyyy-MM-dd"),
            TimeSlotEt = currentSlot.Value,
            ReleaseImmediately = immediate
        });
    })
    .WithName("RunOpsCurrentEtSlotNow")
    .WithSummary("Enqueues the current 30-minute ET slot fan-out immediately in Hangfire.");

    // Authenticated Apify webhook ingress (/api/webhooks/apify)
    app.MapApifyWebhookEndpoints();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "StockEmailSystem.ControlPlane terminated unexpectedly.");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program;
