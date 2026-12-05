using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Repositories;

/// <summary>
/// PostgreSQL implementation of IWebhookRunStore supporting durable asynchronous webhook runs,
/// idempotent waiter registration, and multi-webhook fan-in readiness detection.
/// </summary>
public sealed class PostgresWebhookRunStore : IWebhookRunStore
{
    private readonly StockEmailDbContext _dbContext;
    private readonly NpgsqlDataSource _dataSource;
    private readonly TimeProvider _timeProvider;

    public PostgresWebhookRunStore(
        StockEmailDbContext dbContext,
        NpgsqlDataSource dataSource,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _dataSource = dataSource;
        _timeProvider = timeProvider;
    }

    public async Task<InFlightWebhookRun> RegisterRunAsync(
        InFlightWebhookRun run,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        var nowUtc = _timeProvider.GetUtcNow();
        if (run.CreatedAtUtc == default)
        {
            run.CreatedAtUtc = nowUtc;
        }

        run.UpdatedAtUtc = nowUtc;

        const string sql = """
            INSERT INTO public.in_flight_webhook_runs (
                run_id, data_source_id, et_date, time_slot,
                default_dataset_id, services_json, status,
                timeout_at_utc, created_at_utc, updated_at_utc, error_message
            )
            VALUES (
                @run_id, @data_source_id, @et_date, @time_slot,
                @default_dataset_id, CAST(@services_json AS jsonb), @status,
                @timeout_at_utc, @created_at_utc, @updated_at_utc, @error_message
            )
            ON CONFLICT (run_id) DO NOTHING;
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("run_id", run.RunId);
        cmd.Parameters.AddWithValue("data_source_id", run.DataSourceId);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = run.EtDate });
        cmd.Parameters.AddWithValue("time_slot", run.TimeSlot);
        cmd.Parameters.AddWithValue("default_dataset_id", (object?)run.DefaultDatasetId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("services_json", string.IsNullOrWhiteSpace(run.ServicesJson) ? "[]" : run.ServicesJson);
        cmd.Parameters.AddWithValue("status", WebhookRunStatusValues.ToDatabaseValue(run.Status));
        cmd.Parameters.AddWithValue("timeout_at_utc", run.TimeoutAtUtc);
        cmd.Parameters.AddWithValue("created_at_utc", run.CreatedAtUtc);
        cmd.Parameters.AddWithValue("updated_at_utc", run.UpdatedAtUtc);
        cmd.Parameters.AddWithValue("error_message", (object?)run.ErrorMessage ?? DBNull.Value);

        await cmd.ExecuteNonQueryAsync(cancellationToken);

        return await GetByRunIdAsync(run.RunId, cancellationToken) ?? run;
    }

    public async Task<InFlightWebhookRun?> GetByRunIdAsync(
        string runId,
        CancellationToken cancellationToken = default) =>
        await _dbContext.InFlightWebhookRuns
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.RunId == runId, cancellationToken);

    public async Task<InFlightWebhookRun?> FindActiveRunForServiceAsync(
        string dataSourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var candidates = await _dbContext.InFlightWebhookRuns
            .AsNoTracking()
            .Where(r => r.DataSourceId == dataSourceId &&
                        r.EtDate == etDate &&
                        r.TimeSlot == timeSlot.Value &&
                        r.Status == WebhookRunStatus.AwaitingWebhook &&
                        r.TimeoutAtUtc > nowUtc)
            .OrderByDescending(r => r.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        foreach (var candidate in candidates)
        {
            var services = ParseServiceList(candidate.ServicesJson);
            if (services.Any(s => string.Equals(s, service.Value, StringComparison.OrdinalIgnoreCase)))
            {
                return candidate;
            }
        }

        return null;
    }

    public async Task AttachWaiterAsync(
        WebhookJobWaiter waiter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(waiter);

        var waiterId = waiter.WaiterId == Guid.Empty ? Guid.NewGuid() : waiter.WaiterId;
        var createdAtUtc = waiter.CreatedAtUtc == default ? _timeProvider.GetUtcNow() : waiter.CreatedAtUtc;

        const string sql = """
            INSERT INTO public.webhook_job_waiters (
                waiter_id, run_id, job_id, et_date, time_slot,
                correlation_id, release_immediately, created_at_utc
            )
            VALUES (
                @waiter_id, @run_id, @job_id, @et_date, @time_slot,
                @correlation_id, @release_immediately, @created_at_utc
            )
            ON CONFLICT (run_id, job_id, et_date, time_slot, correlation_id) DO UPDATE
            SET release_immediately = webhook_job_waiters.release_immediately OR EXCLUDED.release_immediately;
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("waiter_id", waiterId);
        cmd.Parameters.AddWithValue("run_id", waiter.RunId);
        cmd.Parameters.AddWithValue("job_id", waiter.JobId);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = waiter.EtDate });
        cmd.Parameters.AddWithValue("time_slot", waiter.TimeSlot);
        cmd.Parameters.AddWithValue("correlation_id", waiter.CorrelationId);
        cmd.Parameters.AddWithValue("release_immediately", waiter.ReleaseImmediately);
        cmd.Parameters.AddWithValue("created_at_utc", createdAtUtc);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task<bool> MarkRunCompletedAsync(string runId, CancellationToken cancellationToken = default) =>
        TransitionRunStatusAsync(runId, WebhookRunStatus.Completed, errorMessage: null, cancellationToken);

    public Task<bool> MarkRunFailedAsync(string runId, string errorMessage, CancellationToken cancellationToken = default) =>
        TransitionRunStatusAsync(runId, WebhookRunStatus.Failed, errorMessage, cancellationToken);

    public Task<bool> MarkRunTimedOutAsync(string runId, string errorMessage, CancellationToken cancellationToken = default) =>
        TransitionRunStatusAsync(runId, WebhookRunStatus.TimedOut, errorMessage, cancellationToken);

    public async Task<IReadOnlyList<ReadyWebhookJobResume>> GetReadyJobsToResumeForRunAsync(
        string runId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        const string sql = """
            SELECT
                w.job_id,
                w.et_date,
                w.time_slot,
                w.correlation_id,
                EXISTS (
                    SELECT 1
                    FROM public.webhook_job_waiters w3
                    WHERE w3.job_id = w.job_id
                      AND w3.et_date = w.et_date
                      AND w3.time_slot = w.time_slot
                      AND w3.correlation_id = w.correlation_id
                      AND w3.release_immediately
                ) AS release_immediately
            FROM public.webhook_job_waiters w
            WHERE w.run_id = @run_id
              AND NOT EXISTS (
                  SELECT 1
                  FROM public.webhook_job_waiters w2
                  INNER JOIN public.in_flight_webhook_runs r2 ON r2.run_id = w2.run_id
                  WHERE w2.job_id = w.job_id
                    AND w2.et_date = w.et_date
                    AND w2.time_slot = w.time_slot
                    AND w2.correlation_id = w.correlation_id
                    AND r2.status = 'AWAITING_WEBHOOK'
              )
            GROUP BY w.job_id, w.et_date, w.time_slot, w.correlation_id;
            """;

        var results = new List<ReadyWebhookJobResume>();
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("run_id", runId);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new ReadyWebhookJobResume(
                JobId: reader.GetGuid(0),
                EtDate: reader.GetFieldValue<DateOnly>(1),
                TimeSlot: reader.GetString(2),
                CorrelationId: reader.GetGuid(3),
                ReleaseImmediately: reader.GetBoolean(4)));
        }

        return results;
    }

    public async Task<IReadOnlyList<InFlightWebhookRun>> GetOverdueRunsAsync(
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken = default) =>
        await _dbContext.InFlightWebhookRuns
            .AsNoTracking()
            .Where(r => r.Status == WebhookRunStatus.AwaitingWebhook && r.TimeoutAtUtc <= asOfUtc)
            .OrderBy(r => r.TimeoutAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<InFlightWebhookRun>> GetPendingRunsAsync(
        CancellationToken cancellationToken = default) =>
        await _dbContext.InFlightWebhookRuns
            .AsNoTracking()
            .Where(r => r.Status == WebhookRunStatus.AwaitingWebhook)
            .OrderBy(r => r.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    private async Task<bool> TransitionRunStatusAsync(
        string runId,
        WebhookRunStatus newStatus,
        string? errorMessage,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        const string sql = """
            UPDATE public.in_flight_webhook_runs
            SET
                status = @status,
                error_message = @error_message,
                updated_at_utc = @now_utc
            WHERE run_id = @run_id
              AND status = 'AWAITING_WEBHOOK';
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("run_id", runId);
        cmd.Parameters.AddWithValue("status", WebhookRunStatusValues.ToDatabaseValue(newStatus));
        cmd.Parameters.AddWithValue("error_message", (object?)errorMessage ?? DBNull.Value);
        cmd.Parameters.AddWithValue("now_utc", _timeProvider.GetUtcNow());

        var rows = await cmd.ExecuteNonQueryAsync(cancellationToken);
        return rows > 0;
    }

    private static IReadOnlyList<string> ParseServiceList(string? servicesJson)
    {
        if (string.IsNullOrWhiteSpace(servicesJson))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(servicesJson) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
