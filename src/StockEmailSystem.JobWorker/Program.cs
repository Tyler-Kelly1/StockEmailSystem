using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Serilog;
using StockEmailSystem.DataBuilder;
using StockEmailSystem.DataService;
using StockEmailSystem.EmailFactory;
using StockEmailSystem.Infrastructure;
using StockEmailSystem.Infrastructure.Hosting;
using StockEmailSystem.Scheduler;
using StockEmailSystem.Scheduler.HangfireJobs;

Log.Logger = HostBootstrapExtensions.CreateBootstrapLogger();

try
{
    // Least privilege: JobWorker NEVER loads AWS SES credentials.
    DotEnvConfigurationLoader.LoadFromAncestorDirectory(includeSesCredentials: false);

    var builder = Host.CreateApplicationBuilder(args);

    builder.Configuration.AddStockEmailConfiguration(builder.Environment, includeSesCredentials: false);
    builder.Services.AddStockEmailSerilog(builder.Configuration, "job-worker-");

    builder.Services.AddInfrastructureModule(builder.Configuration);
    builder.Services.AddDataServiceModule(builder.Configuration, registerPollingFallback: false);
    builder.Services.AddDataBuilderModule();
    builder.Services.AddEmailFactoryRenderingModule(builder.Configuration);
    builder.Services.AddHangfireJobEnqueuer();

    var postgresConnectionString = builder.Configuration.GetConnectionString("Postgres")
        ?? throw new InvalidOperationException(
            "PostgreSQL connection string 'ConnectionStrings:Postgres' is required for JobWorker.");

    builder.Services.AddHangfire(config => config
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(opts => opts.UseNpgsqlConnection(postgresConnectionString)));

    var workerConcurrency = Math.Clamp(builder.Configuration.GetValue("JobWorker:Concurrency", 10), 1, 100);
    builder.Services.AddHangfireServer(options =>
    {
        options.ServerName = $"StockEmailSystem-JobWorker-{Environment.MachineName}-{Guid.NewGuid():N}"[..48];
        options.Queues = [JobQueueNames.JobWorkers];
        options.WorkerCount = workerConcurrency;
    });

    var host = builder.Build();
    await host.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "StockEmailSystem.JobWorker terminated unexpectedly.");
    throw;
}
finally
{
    Log.CloseAndFlush();
}
