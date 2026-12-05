using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.Infrastructure.Caching;

/// <summary>
/// V3 PostgreSQL two-layer distributed cache implementing atomic PG LOCK GATE lease acquisition
/// against UNLOGGED tables "raw_data_cache" and "data_combination_cache".
/// Every database operation executes as a short, standalone atomic command (zero transactions held across I/O).
/// </summary>
public sealed class PostgresDataSourceCache : IDistributedDataCache
{
    private static readonly TimeSpan DefaultFailedRetentionTtl = TimeSpan.FromHours(1);

    private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();

    private readonly NpgsqlDataSource _dataSource;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PostgresDataSourceCache> _logger;

    public PostgresDataSourceCache(
        NpgsqlDataSource dataSource,
        TimeProvider timeProvider,
        ILogger<PostgresDataSourceCache> logger)
    {
        _dataSource = dataSource;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<CacheLeaseOutcome<DataSourceRawPayload>> TryAcquireRawGateAsync(
        string dataSourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string ownerWorkerId,
        TimeSpan leaseDuration,
        int maxAttempts = 3,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSourceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerWorkerId);

        const string sql = """
            INSERT INTO public.raw_data_cache (
                data_source, service, et_date, time_slot,
                status, payload_json, owner_worker_id, attempt_count,
                locked_until_utc, retry_after_utc, expires_at_utc, error_message, updated_at_utc
            )
            VALUES (
                @data_source, @service, @et_date, @time_slot,
                'PENDING', NULL, @owner_worker_id, 1,
                @locked_until_utc, NULL, @pending_expires_at_utc, NULL, @now_utc
            )
            ON CONFLICT (data_source, service, et_date, time_slot) DO UPDATE
            SET
                status = 'PENDING',
                payload_json = NULL,
                owner_worker_id = EXCLUDED.owner_worker_id,
                attempt_count = CASE
                    WHEN raw_data_cache.expires_at_utc <= @now_utc THEN 1
                    ELSE raw_data_cache.attempt_count + 1
                END,
                locked_until_utc = EXCLUDED.locked_until_utc,
                retry_after_utc = NULL,
                expires_at_utc = EXCLUDED.expires_at_utc,
                error_message = NULL,
                updated_at_utc = @now_utc
            WHERE
                raw_data_cache.expires_at_utc <= @now_utc
                OR (raw_data_cache.status = 'PENDING'
                    AND (raw_data_cache.locked_until_utc IS NULL OR raw_data_cache.locked_until_utc <= @now_utc))
                OR (raw_data_cache.status = 'FAILED'
                    AND (raw_data_cache.retry_after_utc IS NULL OR raw_data_cache.retry_after_utc <= @now_utc)
                    AND raw_data_cache.attempt_count < @max_attempts)
            RETURNING owner_worker_id, attempt_count, locked_until_utc;
            """;

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var nowUtc = _timeProvider.GetUtcNow();
            var lockedUntilUtc = nowUtc.Add(leaseDuration);
            var pendingExpiresAtUtc = lockedUntilUtc.AddMinutes(30);

            await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
            await using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("data_source", dataSourceId);
            cmd.Parameters.AddWithValue("service", service.Value);
            cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = etDate });
            cmd.Parameters.AddWithValue("time_slot", timeSlot.Value);
            cmd.Parameters.AddWithValue("owner_worker_id", ownerWorkerId);
            cmd.Parameters.AddWithValue("locked_until_utc", lockedUntilUtc);
            cmd.Parameters.AddWithValue("pending_expires_at_utc", pendingExpiresAtUtc);
            cmd.Parameters.AddWithValue("now_utc", nowUtc);
            cmd.Parameters.AddWithValue("max_attempts", maxAttempts);

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                var acquiredOwner = reader.GetString(0);
                var attemptCount = reader.GetInt32(1);
                var leaseExpiry = reader.GetFieldValue<DateTimeOffset>(2);

                return new CacheLeaseOutcome<DataSourceRawPayload>(
                    CacheLeaseOutcomeKind.Acquired,
                    OwnerWorkerId: acquiredOwner,
                    LockedUntilUtc: leaseExpiry,
                    AttemptCount: attemptCount);
            }

            await reader.DisposeAsync();

            var state = await ReadRawStateInternalAsync(conn, dataSourceId, service, etDate, timeSlot, nowUtc, cancellationToken);
            if (state is not null)
            {
                return state;
            }
        }

        return new CacheLeaseOutcome<DataSourceRawPayload>(CacheLeaseOutcomeKind.Missing);
    }

    public async Task<CacheLeaseOutcome<DataSourceRawPayload>> GetRawGateStateAsync(
        string dataSourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSourceId);

        var nowUtc = _timeProvider.GetUtcNow();
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        var state = await ReadRawStateInternalAsync(conn, dataSourceId, service, etDate, timeSlot, nowUtc, cancellationToken);
        return state ?? new CacheLeaseOutcome<DataSourceRawPayload>(CacheLeaseOutcomeKind.Missing);
    }

    public async Task MarkRawReadyAsync(
        DataSourceRawPayload payload,
        TimeSpan ttl,
        string? ownerWorkerId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (ttl <= TimeSpan.Zero)
        {
            return;
        }

        const string sql = """
            INSERT INTO public.raw_data_cache (
                data_source, service, et_date, time_slot,
                status, payload_json, owner_worker_id, attempt_count,
                locked_until_utc, retry_after_utc, expires_at_utc, error_message, updated_at_utc
            )
            VALUES (
                @data_source, @service, @et_date, @time_slot,
                'READY', CAST(@payload_json AS jsonb), @owner_worker_id, 1,
                NULL, NULL, @expires_at_utc, NULL, @now_utc
            )
            ON CONFLICT (data_source, service, et_date, time_slot) DO UPDATE
            SET
                status = 'READY',
                payload_json = CAST(@payload_json AS jsonb),
                owner_worker_id = COALESCE(@owner_worker_id, raw_data_cache.owner_worker_id),
                locked_until_utc = NULL,
                retry_after_utc = NULL,
                expires_at_utc = @expires_at_utc,
                error_message = NULL,
                updated_at_utc = @now_utc;
            """;

        var nowUtc = _timeProvider.GetUtcNow();
        var expiresAtUtc = nowUtc.Add(ttl);
        var json = JsonSerializer.Serialize(payload, SerializerOptions);

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("data_source", payload.DataSourceId);
        cmd.Parameters.AddWithValue("service", payload.Service.Value);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = payload.EtDate });
        cmd.Parameters.AddWithValue("time_slot", payload.TimeSlot.Value);
        cmd.Parameters.AddWithValue("payload_json", json);
        cmd.Parameters.AddWithValue("owner_worker_id", (object?)ownerWorkerId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("expires_at_utc", expiresAtUtc);
        cmd.Parameters.AddWithValue("now_utc", nowUtc);

        await cmd.ExecuteNonQueryAsync(cancellationToken);

        _logger.LogDebug(
            "[PG LOCK GATE] Marked raw_data_cache READY for {DataSource}/{Service}/{EtDate}T{Slot} (Expires: {ExpiresAt:O}).",
            payload.DataSourceId,
            payload.Service.Value,
            payload.EtDate,
            payload.TimeSlot.Value,
            expiresAtUtc);
    }

    public async Task MarkRawFailedAsync(
        string dataSourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string errorMessage,
        TimeSpan cooldownDuration,
        TimeSpan? retentionTtl = null,
        string? ownerWorkerId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSourceId);

        const string sql = """
            INSERT INTO public.raw_data_cache (
                data_source, service, et_date, time_slot,
                status, payload_json, owner_worker_id, attempt_count,
                locked_until_utc, retry_after_utc, expires_at_utc, error_message, updated_at_utc
            )
            VALUES (
                @data_source, @service, @et_date, @time_slot,
                'FAILED', NULL, @owner_worker_id, 1,
                NULL, @retry_after_utc, @expires_at_utc, @error_message, @now_utc
            )
            ON CONFLICT (data_source, service, et_date, time_slot) DO UPDATE
            SET
                status = 'FAILED',
                payload_json = NULL,
                locked_until_utc = NULL,
                retry_after_utc = @retry_after_utc,
                expires_at_utc = @expires_at_utc,
                error_message = @error_message,
                updated_at_utc = @now_utc
            WHERE raw_data_cache.status <> 'READY'
              AND (@owner_worker_id IS NULL OR raw_data_cache.owner_worker_id = @owner_worker_id);
            """;

        var nowUtc = _timeProvider.GetUtcNow();
        var retryAfterUtc = nowUtc.Add(cooldownDuration);
        var expiresAtUtc = nowUtc.Add(retentionTtl ?? DefaultFailedRetentionTtl);

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("data_source", dataSourceId);
        cmd.Parameters.AddWithValue("service", service.Value);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = etDate });
        cmd.Parameters.AddWithValue("time_slot", timeSlot.Value);
        cmd.Parameters.AddWithValue("owner_worker_id", (object?)ownerWorkerId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("retry_after_utc", retryAfterUtc);
        cmd.Parameters.AddWithValue("expires_at_utc", expiresAtUtc);
        cmd.Parameters.AddWithValue("error_message", errorMessage);
        cmd.Parameters.AddWithValue("now_utc", nowUtc);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> ExtendRawLeaseAsync(
        string dataSourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string ownerWorkerId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSourceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerWorkerId);

        const string sql = """
            UPDATE public.raw_data_cache
            SET
                locked_until_utc = @locked_until_utc,
                expires_at_utc = GREATEST(expires_at_utc, @pending_expires_at_utc),
                updated_at_utc = @now_utc
            WHERE data_source = @data_source
              AND service = @service
              AND et_date = @et_date
              AND time_slot = @time_slot
              AND status = 'PENDING'
              AND owner_worker_id = @owner_worker_id;
            """;

        var nowUtc = _timeProvider.GetUtcNow();
        var lockedUntilUtc = nowUtc.Add(leaseDuration);
        var pendingExpiresAtUtc = lockedUntilUtc.AddMinutes(30);

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("data_source", dataSourceId);
        cmd.Parameters.AddWithValue("service", service.Value);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = etDate });
        cmd.Parameters.AddWithValue("time_slot", timeSlot.Value);
        cmd.Parameters.AddWithValue("owner_worker_id", ownerWorkerId);
        cmd.Parameters.AddWithValue("locked_until_utc", lockedUntilUtc);
        cmd.Parameters.AddWithValue("pending_expires_at_utc", pendingExpiresAtUtc);
        cmd.Parameters.AddWithValue("now_utc", nowUtc);

        var rows = await cmd.ExecuteNonQueryAsync(cancellationToken);
        return rows > 0;
    }

    public async Task<CacheLeaseOutcome<ServiceCombinationReport>> TryAcquireCombinationGateAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string promptHash,
        string ownerWorkerId,
        TimeSpan leaseDuration,
        int maxAttempts = 3,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentException.ThrowIfNullOrWhiteSpace(promptHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerWorkerId);

        const string sql = """
            INSERT INTO public.data_combination_cache (
                service, canonical_sources_key, et_date, time_slot, prompt_hash,
                status, is_degraded, report_json, owner_worker_id, attempt_count,
                locked_until_utc, retry_after_utc, expires_at_utc, error_message, updated_at_utc
            )
            VALUES (
                @service, @canonical_sources_key, @et_date, @time_slot, @prompt_hash,
                'PENDING', FALSE, NULL, @owner_worker_id, 1,
                @locked_until_utc, NULL, @pending_expires_at_utc, NULL, @now_utc
            )
            ON CONFLICT (service, canonical_sources_key, et_date, time_slot, prompt_hash) DO UPDATE
            SET
                status = 'PENDING',
                is_degraded = FALSE,
                report_json = NULL,
                owner_worker_id = EXCLUDED.owner_worker_id,
                attempt_count = CASE
                    WHEN data_combination_cache.expires_at_utc <= @now_utc THEN 1
                    ELSE data_combination_cache.attempt_count + 1
                END,
                locked_until_utc = EXCLUDED.locked_until_utc,
                retry_after_utc = NULL,
                expires_at_utc = EXCLUDED.expires_at_utc,
                error_message = NULL,
                updated_at_utc = @now_utc
            WHERE
                data_combination_cache.expires_at_utc <= @now_utc
                OR (data_combination_cache.status = 'PENDING'
                    AND (data_combination_cache.locked_until_utc IS NULL OR data_combination_cache.locked_until_utc <= @now_utc))
                OR (data_combination_cache.status = 'FAILED'
                    AND (data_combination_cache.retry_after_utc IS NULL OR data_combination_cache.retry_after_utc <= @now_utc)
                    AND data_combination_cache.attempt_count < @max_attempts)
            RETURNING owner_worker_id, attempt_count, locked_until_utc;
            """;

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var nowUtc = _timeProvider.GetUtcNow();
            var lockedUntilUtc = nowUtc.Add(leaseDuration);
            var pendingExpiresAtUtc = lockedUntilUtc.AddMinutes(30);

            await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
            await using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("service", selection.Service.Value);
            cmd.Parameters.AddWithValue("canonical_sources_key", selection.CanonicalSourcesKey);
            cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = etDate });
            cmd.Parameters.AddWithValue("time_slot", timeSlot.Value);
            cmd.Parameters.AddWithValue("prompt_hash", promptHash);
            cmd.Parameters.AddWithValue("owner_worker_id", ownerWorkerId);
            cmd.Parameters.AddWithValue("locked_until_utc", lockedUntilUtc);
            cmd.Parameters.AddWithValue("pending_expires_at_utc", pendingExpiresAtUtc);
            cmd.Parameters.AddWithValue("now_utc", nowUtc);
            cmd.Parameters.AddWithValue("max_attempts", maxAttempts);

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                var acquiredOwner = reader.GetString(0);
                var attemptCount = reader.GetInt32(1);
                var leaseExpiry = reader.GetFieldValue<DateTimeOffset>(2);

                return new CacheLeaseOutcome<ServiceCombinationReport>(
                    CacheLeaseOutcomeKind.Acquired,
                    OwnerWorkerId: acquiredOwner,
                    LockedUntilUtc: leaseExpiry,
                    AttemptCount: attemptCount);
            }

            await reader.DisposeAsync();

            var state = await ReadCombinationStateInternalAsync(
                conn,
                selection,
                etDate,
                timeSlot,
                promptHash,
                nowUtc,
                cancellationToken);
            if (state is not null)
            {
                return state;
            }
        }

        return new CacheLeaseOutcome<ServiceCombinationReport>(CacheLeaseOutcomeKind.Missing);
    }

    public async Task<CacheLeaseOutcome<ServiceCombinationReport>> GetCombinationGateStateAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string promptHash,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentException.ThrowIfNullOrWhiteSpace(promptHash);

        var nowUtc = _timeProvider.GetUtcNow();
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        var state = await ReadCombinationStateInternalAsync(
            conn,
            selection,
            etDate,
            timeSlot,
            promptHash,
            nowUtc,
            cancellationToken);

        return state ?? new CacheLeaseOutcome<ServiceCombinationReport>(CacheLeaseOutcomeKind.Missing);
    }

    public async Task MarkCombinationReadyAsync(
        ServiceCombinationReport report,
        TimeSpan ttl,
        bool isDegraded = false,
        string? ownerWorkerId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (ttl <= TimeSpan.Zero)
        {
            return;
        }

        const string sql = """
            INSERT INTO public.data_combination_cache (
                service, canonical_sources_key, et_date, time_slot, prompt_hash,
                status, is_degraded, report_json, owner_worker_id, attempt_count,
                locked_until_utc, retry_after_utc, expires_at_utc, error_message, updated_at_utc
            )
            VALUES (
                @service, @canonical_sources_key, @et_date, @time_slot, @prompt_hash,
                'READY', @is_degraded, CAST(@report_json AS jsonb), @owner_worker_id, 1,
                NULL, NULL, @expires_at_utc, NULL, @now_utc
            )
            ON CONFLICT (service, canonical_sources_key, et_date, time_slot, prompt_hash) DO UPDATE
            SET
                status = 'READY',
                is_degraded = @is_degraded,
                report_json = CAST(@report_json AS jsonb),
                owner_worker_id = COALESCE(@owner_worker_id, data_combination_cache.owner_worker_id),
                locked_until_utc = NULL,
                retry_after_utc = NULL,
                expires_at_utc = @expires_at_utc,
                error_message = NULL,
                updated_at_utc = @now_utc;
            """;

        var nowUtc = _timeProvider.GetUtcNow();
        var expiresAtUtc = nowUtc.Add(ttl);
        var canonicalSourcesKey = string.Join(
            ",",
            report.CanonicalDataSources.OrderBy(s => s, StringComparer.OrdinalIgnoreCase));
        var json = JsonSerializer.Serialize(report, SerializerOptions);

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("service", report.Service.Value);
        cmd.Parameters.AddWithValue("canonical_sources_key", canonicalSourcesKey);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = report.EtDate });
        cmd.Parameters.AddWithValue("time_slot", report.TimeSlot.Value);
        cmd.Parameters.AddWithValue("prompt_hash", report.PromptHash);
        cmd.Parameters.AddWithValue("is_degraded", isDegraded);
        cmd.Parameters.AddWithValue("report_json", json);
        cmd.Parameters.AddWithValue("owner_worker_id", (object?)ownerWorkerId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("expires_at_utc", expiresAtUtc);
        cmd.Parameters.AddWithValue("now_utc", nowUtc);

        await cmd.ExecuteNonQueryAsync(cancellationToken);

        _logger.LogDebug(
            "[PG LOCK GATE] Marked data_combination_cache READY for {Service}/[{Sources}]/{EtDate}T{Slot} (Degraded={IsDegraded}, Expires={ExpiresAt:O}).",
            report.Service.Value,
            canonicalSourcesKey,
            report.EtDate,
            report.TimeSlot.Value,
            isDegraded,
            expiresAtUtc);
    }

    public async Task MarkCombinationFailedAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string promptHash,
        string errorMessage,
        TimeSpan cooldownDuration,
        TimeSpan? retentionTtl = null,
        string? ownerWorkerId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentException.ThrowIfNullOrWhiteSpace(promptHash);

        const string sql = """
            INSERT INTO public.data_combination_cache (
                service, canonical_sources_key, et_date, time_slot, prompt_hash,
                status, is_degraded, report_json, owner_worker_id, attempt_count,
                locked_until_utc, retry_after_utc, expires_at_utc, error_message, updated_at_utc
            )
            VALUES (
                @service, @canonical_sources_key, @et_date, @time_slot, @prompt_hash,
                'FAILED', FALSE, NULL, @owner_worker_id, 1,
                NULL, @retry_after_utc, @expires_at_utc, @error_message, @now_utc
            )
            ON CONFLICT (service, canonical_sources_key, et_date, time_slot, prompt_hash) DO UPDATE
            SET
                status = 'FAILED',
                is_degraded = FALSE,
                report_json = NULL,
                locked_until_utc = NULL,
                retry_after_utc = @retry_after_utc,
                expires_at_utc = @expires_at_utc,
                error_message = @error_message,
                updated_at_utc = @now_utc
            WHERE data_combination_cache.status <> 'READY'
              AND (@owner_worker_id IS NULL OR data_combination_cache.owner_worker_id = @owner_worker_id);
            """;

        var nowUtc = _timeProvider.GetUtcNow();
        var retryAfterUtc = nowUtc.Add(cooldownDuration);
        var expiresAtUtc = nowUtc.Add(retentionTtl ?? DefaultFailedRetentionTtl);

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("service", selection.Service.Value);
        cmd.Parameters.AddWithValue("canonical_sources_key", selection.CanonicalSourcesKey);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = etDate });
        cmd.Parameters.AddWithValue("time_slot", timeSlot.Value);
        cmd.Parameters.AddWithValue("prompt_hash", promptHash);
        cmd.Parameters.AddWithValue("owner_worker_id", (object?)ownerWorkerId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("retry_after_utc", retryAfterUtc);
        cmd.Parameters.AddWithValue("expires_at_utc", expiresAtUtc);
        cmd.Parameters.AddWithValue("error_message", errorMessage);
        cmd.Parameters.AddWithValue("now_utc", nowUtc);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task ReleaseCombinationLeaseAsync(
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string promptHash,
        string ownerWorkerId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentException.ThrowIfNullOrWhiteSpace(promptHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerWorkerId);

        const string sql = """
            DELETE FROM public.data_combination_cache
            WHERE service = @service
              AND canonical_sources_key = @canonical_sources_key
              AND et_date = @et_date
              AND time_slot = @time_slot
              AND prompt_hash = @prompt_hash
              AND status = 'PENDING'
              AND owner_worker_id = @owner_worker_id;
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("service", selection.Service.Value);
        cmd.Parameters.AddWithValue("canonical_sources_key", selection.CanonicalSourcesKey);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = etDate });
        cmd.Parameters.AddWithValue("time_slot", timeSlot.Value);
        cmd.Parameters.AddWithValue("prompt_hash", promptHash);
        cmd.Parameters.AddWithValue("owner_worker_id", ownerWorkerId);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> DeleteExpiredRawBatchAsync(
        int batchSize = 1000,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            DELETE FROM public.raw_data_cache
            WHERE ctid IN (
                SELECT ctid
                FROM public.raw_data_cache
                WHERE expires_at_utc <= @now_utc
                LIMIT @batch_size
            );
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("now_utc", _timeProvider.GetUtcNow());
        cmd.Parameters.AddWithValue("batch_size", Math.Max(1, batchSize));

        return await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> DeleteExpiredCombinationBatchAsync(
        int batchSize = 1000,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            DELETE FROM public.data_combination_cache
            WHERE ctid IN (
                SELECT ctid
                FROM public.data_combination_cache
                WHERE expires_at_utc <= @now_utc
                LIMIT @batch_size
            );
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("now_utc", _timeProvider.GetUtcNow());
        cmd.Parameters.AddWithValue("batch_size", Math.Max(1, batchSize));

        return await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<StaleLeaseReclaimResult> ReclaimStalePendingLeasesAsync(
        CancellationToken cancellationToken = default)
    {
        const string rawSql = """
            UPDATE public.raw_data_cache
            SET
                status = 'FAILED',
                locked_until_utc = NULL,
                retry_after_utc = @now_utc,
                error_message = 'Reclaimed stale PENDING lease',
                updated_at_utc = @now_utc
            WHERE status = 'PENDING'
              AND locked_until_utc IS NOT NULL
              AND locked_until_utc <= @now_utc;
            """;

        const string comboSql = """
            UPDATE public.data_combination_cache
            SET
                status = 'FAILED',
                locked_until_utc = NULL,
                retry_after_utc = @now_utc,
                error_message = 'Reclaimed stale PENDING lease',
                updated_at_utc = @now_utc
            WHERE status = 'PENDING'
              AND locked_until_utc IS NOT NULL
              AND locked_until_utc <= @now_utc;
            """;

        var nowUtc = _timeProvider.GetUtcNow();
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        int rawReclaimed;
        await using (var rawCmd = new NpgsqlCommand(rawSql, conn))
        {
            rawCmd.Parameters.AddWithValue("now_utc", nowUtc);
            rawReclaimed = await rawCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        int comboReclaimed;
        await using (var comboCmd = new NpgsqlCommand(comboSql, conn))
        {
            comboCmd.Parameters.AddWithValue("now_utc", nowUtc);
            comboReclaimed = await comboCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        return new StaleLeaseReclaimResult(rawReclaimed, comboReclaimed);
    }

    private static async Task<CacheLeaseOutcome<DataSourceRawPayload>?> ReadRawStateInternalAsync(
        NpgsqlConnection conn,
        string dataSourceId,
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT status, payload_json, owner_worker_id, attempt_count,
                   locked_until_utc, retry_after_utc, expires_at_utc, error_message
            FROM public.raw_data_cache
            WHERE data_source = @data_source
              AND service = @service
              AND et_date = @et_date
              AND time_slot = @time_slot;
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("data_source", dataSourceId);
        cmd.Parameters.AddWithValue("service", service.Value);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = etDate });
        cmd.Parameters.AddWithValue("time_slot", timeSlot.Value);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var status = CacheGateStatusValues.FromDatabaseValue(reader.GetString(0));
        var payloadJson = reader.IsDBNull(1) ? null : reader.GetString(1);
        var ownerWorkerId = reader.IsDBNull(2) ? null : reader.GetString(2);
        var attemptCount = reader.GetInt32(3);
        var lockedUntilUtc = reader.IsDBNull(4) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(4);
        var retryAfterUtc = reader.IsDBNull(5) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(5);
        var expiresAtUtc = reader.GetFieldValue<DateTimeOffset>(6);
        var errorMessage = reader.IsDBNull(7) ? null : reader.GetString(7);

        if (status == CacheGateStatus.Ready)
        {
            if (expiresAtUtc > nowUtc && !string.IsNullOrWhiteSpace(payloadJson))
            {
                var payload = JsonSerializer.Deserialize<DataSourceRawPayload>(payloadJson, SerializerOptions);
                return new CacheLeaseOutcome<DataSourceRawPayload>(
                    CacheLeaseOutcomeKind.Hit,
                    Value: payload,
                    OwnerWorkerId: ownerWorkerId,
                    AttemptCount: attemptCount);
            }

            return new CacheLeaseOutcome<DataSourceRawPayload>(CacheLeaseOutcomeKind.Missing);
        }

        if (status == CacheGateStatus.Failed)
        {
            return new CacheLeaseOutcome<DataSourceRawPayload>(
                CacheLeaseOutcomeKind.FailedCooldown,
                OwnerWorkerId: ownerWorkerId,
                RetryAfterUtc: retryAfterUtc,
                AttemptCount: attemptCount,
                ErrorMessage: errorMessage);
        }

        return new CacheLeaseOutcome<DataSourceRawPayload>(
            CacheLeaseOutcomeKind.PendingByOther,
            OwnerWorkerId: ownerWorkerId,
            LockedUntilUtc: lockedUntilUtc,
            AttemptCount: attemptCount,
            ErrorMessage: errorMessage);
    }

    private static async Task<CacheLeaseOutcome<ServiceCombinationReport>?> ReadCombinationStateInternalAsync(
        NpgsqlConnection conn,
        ServiceSourceSelection selection,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string promptHash,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT status, is_degraded, report_json, owner_worker_id, attempt_count,
                   locked_until_utc, retry_after_utc, expires_at_utc, error_message
            FROM public.data_combination_cache
            WHERE service = @service
              AND canonical_sources_key = @canonical_sources_key
              AND et_date = @et_date
              AND time_slot = @time_slot
              AND prompt_hash = @prompt_hash;
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("service", selection.Service.Value);
        cmd.Parameters.AddWithValue("canonical_sources_key", selection.CanonicalSourcesKey);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = etDate });
        cmd.Parameters.AddWithValue("time_slot", timeSlot.Value);
        cmd.Parameters.AddWithValue("prompt_hash", promptHash);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var status = CacheGateStatusValues.FromDatabaseValue(reader.GetString(0));
        var isDegraded = reader.GetBoolean(1);
        var reportJson = reader.IsDBNull(2) ? null : reader.GetString(2);
        var ownerWorkerId = reader.IsDBNull(3) ? null : reader.GetString(3);
        var attemptCount = reader.GetInt32(4);
        var lockedUntilUtc = reader.IsDBNull(5) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(5);
        var retryAfterUtc = reader.IsDBNull(6) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(6);
        var expiresAtUtc = reader.GetFieldValue<DateTimeOffset>(7);
        var errorMessage = reader.IsDBNull(8) ? null : reader.GetString(8);

        if (status == CacheGateStatus.Ready)
        {
            if (expiresAtUtc > nowUtc && !string.IsNullOrWhiteSpace(reportJson))
            {
                var report = JsonSerializer.Deserialize<ServiceCombinationReport>(reportJson, SerializerOptions);
                return new CacheLeaseOutcome<ServiceCombinationReport>(
                    CacheLeaseOutcomeKind.Hit,
                    Value: report,
                    OwnerWorkerId: ownerWorkerId,
                    AttemptCount: attemptCount,
                    IsDegraded: isDegraded);
            }

            return new CacheLeaseOutcome<ServiceCombinationReport>(CacheLeaseOutcomeKind.Missing);
        }

        if (status == CacheGateStatus.Failed)
        {
            return new CacheLeaseOutcome<ServiceCombinationReport>(
                CacheLeaseOutcomeKind.FailedCooldown,
                OwnerWorkerId: ownerWorkerId,
                RetryAfterUtc: retryAfterUtc,
                AttemptCount: attemptCount,
                IsDegraded: isDegraded,
                ErrorMessage: errorMessage);
        }

        return new CacheLeaseOutcome<ServiceCombinationReport>(
            CacheLeaseOutcomeKind.PendingByOther,
            OwnerWorkerId: ownerWorkerId,
            LockedUntilUtc: lockedUntilUtc,
            AttemptCount: attemptCount,
            IsDegraded: isDegraded,
            ErrorMessage: errorMessage);
    }

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new ServiceNameJsonConverter());
        options.Converters.Add(new TriggerTimeSlotJsonConverter());
        options.Converters.Add(new TickerSymbolJsonConverter());
        return options;
    }

    private sealed class ServiceNameJsonConverter : JsonConverter<ServiceName>
    {
        public override ServiceName Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var raw = ReadValueString(ref reader);
            var parsed = ServiceName.Create(raw);
            return parsed.IsSuccess
                ? parsed.Value
                : throw new JsonException(parsed.Error ?? "Invalid ServiceName value in cache JSON.");
        }

        public override void Write(Utf8JsonWriter writer, ServiceName value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.Value);
    }

    private sealed class TriggerTimeSlotJsonConverter : JsonConverter<TriggerTimeSlot>
    {
        public override TriggerTimeSlot Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var raw = ReadValueString(ref reader);
            var parsed = TriggerTimeSlot.Create(raw);
            return parsed.IsSuccess
                ? parsed.Value
                : throw new JsonException(parsed.Error ?? "Invalid TriggerTimeSlot value in cache JSON.");
        }

        public override void Write(Utf8JsonWriter writer, TriggerTimeSlot value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.Value);
    }

    private sealed class TickerSymbolJsonConverter : JsonConverter<TickerSymbol>
    {
        public override TickerSymbol Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var raw = ReadValueString(ref reader);
            var parsed = TickerSymbol.Create(raw);
            return parsed.IsSuccess
                ? parsed.Value
                : throw new JsonException(parsed.Error ?? "Invalid TickerSymbol value in cache JSON.");
        }

        public override void Write(Utf8JsonWriter writer, TickerSymbol value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.Value);
    }

    private static string? ReadValueString(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString();
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            if (doc.RootElement.TryGetProperty("value", out var prop) ||
                doc.RootElement.TryGetProperty("Value", out prop))
            {
                return prop.GetString();
            }
        }

        throw new JsonException($"Unexpected JSON token {reader.TokenType} when reading domain value object.");
    }
}
