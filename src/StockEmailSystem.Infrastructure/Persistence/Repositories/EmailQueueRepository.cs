using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.Infrastructure.Persistence.Repositories;

/// <summary>
/// PostgreSQL implementation of IEmailQueueRepository backed by durable logged table "email_queue".
/// Guarantees delivery idempotency via UQ_email_queue_job_slot and atomic QUEUED/RELEASE_REQUESTED -> SENDING claims.
/// </summary>
public sealed class EmailQueueRepository : IEmailQueueRepository
{
    private readonly StockEmailDbContext _dbContext;
    private readonly NpgsqlDataSource _dataSource;
    private readonly TimeProvider _timeProvider;

    public EmailQueueRepository(
        StockEmailDbContext dbContext,
        NpgsqlDataSource dataSource,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _dataSource = dataSource;
        _timeProvider = timeProvider;
    }

    public async Task<EmailQueueUpsertResult> UpsertQueuedAsync(
        EmailQueueItem item,
        bool releaseImmediatelyRequested = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        var nowUtc = _timeProvider.GetUtcNow();
        var queueId = item.QueueId == Guid.Empty ? Guid.NewGuid() : item.QueueId;

        const string sql = """
            INSERT INTO public.email_queue (
                queue_id, job_id, user_uuid, et_date, time_slot,
                status, recipient_email, subject, raw_mime, service_count, is_degraded,
                release_at_utc, release_grace_until_utc, sent_at_utc, ses_message_id,
                retry_count, last_error, created_at_utc, updated_at_utc
            )
            VALUES (
                @queue_id, @job_id, @user_uuid, @et_date, @time_slot,
                'QUEUED', @recipient_email, @subject, @raw_mime, @service_count, @is_degraded,
                @release_at_utc, @release_grace_until_utc, NULL, NULL,
                0, NULL, @now_utc, @now_utc
            )
            ON CONFLICT (job_id, et_date, time_slot) DO UPDATE
            SET
                status = CASE
                    WHEN email_queue.status = 'RELEASE_REQUESTED'
                         AND (email_queue.release_grace_until_utc IS NULL OR email_queue.release_grace_until_utc >= @now_utc)
                        THEN 'RELEASE_REQUESTED'
                    ELSE 'QUEUED'
                END,
                recipient_email = EXCLUDED.recipient_email,
                subject = EXCLUDED.subject,
                raw_mime = EXCLUDED.raw_mime,
                service_count = EXCLUDED.service_count,
                is_degraded = EXCLUDED.is_degraded,
                release_at_utc = EXCLUDED.release_at_utc,
                release_grace_until_utc = COALESCE(email_queue.release_grace_until_utc, EXCLUDED.release_grace_until_utc),
                last_error = NULL,
                updated_at_utc = @now_utc
            WHERE email_queue.status NOT IN ('SENT', 'SENDING')
            RETURNING
                queue_id, job_id, user_uuid, et_date, time_slot, status,
                recipient_email, subject, raw_mime, service_count, is_degraded,
                release_at_utc, release_grace_until_utc, sent_at_utc, ses_message_id,
                retry_count, last_error, created_at_utc, updated_at_utc;
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("queue_id", queueId);
        cmd.Parameters.AddWithValue("job_id", item.JobId);
        cmd.Parameters.AddWithValue("user_uuid", item.UserUuid);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = item.EtDate });
        cmd.Parameters.AddWithValue("time_slot", item.TimeSlot);
        cmd.Parameters.AddWithValue("recipient_email", item.RecipientEmail);
        cmd.Parameters.AddWithValue("subject", item.Subject);
        cmd.Parameters.AddWithValue("raw_mime", (object?)item.RawMime ?? DBNull.Value);
        cmd.Parameters.AddWithValue("service_count", item.ServiceCount);
        cmd.Parameters.AddWithValue("is_degraded", item.IsDegraded);
        cmd.Parameters.AddWithValue("release_at_utc", item.ReleaseAtUtc);
        cmd.Parameters.AddWithValue("release_grace_until_utc", (object?)item.ReleaseGraceUntilUtc ?? DBNull.Value);
        cmd.Parameters.AddWithValue("now_utc", nowUtc);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
        {
            var persisted = MapRow(reader);
            var releaseBecauseLateGrace = persisted.Status == EmailQueueStatus.ReleaseRequested &&
                (persisted.ReleaseGraceUntilUtc is null || persisted.ReleaseGraceUntilUtc >= nowUtc);
            var releaseBecauseImmediate = releaseImmediatelyRequested &&
                persisted.Status is EmailQueueStatus.Queued or EmailQueueStatus.ReleaseRequested;

            return new EmailQueueUpsertResult(persisted, releaseBecauseLateGrace || releaseBecauseImmediate);
        }

        await reader.DisposeAsync();

        var existing = await _dbContext.EmailQueue
            .AsNoTracking()
            .FirstAsync(
                e => e.JobId == item.JobId && e.EtDate == item.EtDate && e.TimeSlot == item.TimeSlot,
                cancellationToken);

        return new EmailQueueUpsertResult(existing, ShouldReleaseImmediately: false);
    }

    public async Task<EmailQueueItem?> UpsertReleaseRequestedAsync(
        Guid jobId,
        Guid userUuid,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        string recipientEmail,
        DateTimeOffset releaseAtUtc,
        DateTimeOffset releaseGraceUntilUtc,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = _timeProvider.GetUtcNow();

        const string sql = """
            INSERT INTO public.email_queue (
                queue_id, job_id, user_uuid, et_date, time_slot,
                status, recipient_email, subject, raw_mime, service_count, is_degraded,
                release_at_utc, release_grace_until_utc, sent_at_utc, ses_message_id,
                retry_count, last_error, created_at_utc, updated_at_utc
            )
            VALUES (
                @queue_id, @job_id, @user_uuid, @et_date, @time_slot,
                'RELEASE_REQUESTED', @recipient_email, '', NULL, 0, FALSE,
                @release_at_utc, @release_grace_until_utc, NULL, NULL,
                0, NULL, @now_utc, @now_utc
            )
            ON CONFLICT (job_id, et_date, time_slot) DO UPDATE
            SET
                status = 'RELEASE_REQUESTED',
                release_grace_until_utc = EXCLUDED.release_grace_until_utc,
                updated_at_utc = @now_utc
            WHERE email_queue.status IN ('QUEUED', 'RELEASE_REQUESTED')
              AND email_queue.raw_mime IS NULL
            RETURNING
                queue_id, job_id, user_uuid, et_date, time_slot, status,
                recipient_email, subject, raw_mime, service_count, is_degraded,
                release_at_utc, release_grace_until_utc, sent_at_utc, ses_message_id,
                retry_count, last_error, created_at_utc, updated_at_utc;
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("queue_id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("job_id", jobId);
        cmd.Parameters.AddWithValue("user_uuid", userUuid);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = etDate });
        cmd.Parameters.AddWithValue("time_slot", timeSlot.Value);
        cmd.Parameters.AddWithValue("recipient_email", recipientEmail);
        cmd.Parameters.AddWithValue("release_at_utc", releaseAtUtc);
        cmd.Parameters.AddWithValue("release_grace_until_utc", releaseGraceUntilUtc);
        cmd.Parameters.AddWithValue("now_utc", nowUtc);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapRow(reader) : null;
    }

    public async Task<EmailQueueItem?> TryClaimForSendingAsync(
        Guid jobId,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE public.email_queue
            SET status = 'SENDING', updated_at_utc = @now_utc
            WHERE job_id = @job_id
              AND et_date = @et_date
              AND time_slot = @time_slot
              AND status IN ('QUEUED', 'RELEASE_REQUESTED')
              AND raw_mime IS NOT NULL
            RETURNING
                queue_id, job_id, user_uuid, et_date, time_slot, status,
                recipient_email, subject, raw_mime, service_count, is_degraded,
                release_at_utc, release_grace_until_utc, sent_at_utc, ses_message_id,
                retry_count, last_error, created_at_utc, updated_at_utc;
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("job_id", jobId);
        cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = etDate });
        cmd.Parameters.AddWithValue("time_slot", timeSlot.Value);
        cmd.Parameters.AddWithValue("now_utc", _timeProvider.GetUtcNow());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapRow(reader) : null;
    }

    public async Task MarkSentAsync(
        Guid queueId,
        string sesMessageId,
        DateTimeOffset sentAtUtc,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE public.email_queue
            SET
                status = 'SENT',
                ses_message_id = @ses_message_id,
                sent_at_utc = @sent_at_utc,
                last_error = NULL,
                updated_at_utc = @now_utc
            WHERE queue_id = @queue_id;
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("queue_id", queueId);
        cmd.Parameters.AddWithValue("ses_message_id", sesMessageId);
        cmd.Parameters.AddWithValue("sent_at_utc", sentAtUtc);
        cmd.Parameters.AddWithValue("now_utc", _timeProvider.GetUtcNow());

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task MarkFailedAsync(
        Guid queueId,
        string errorMessage,
        bool allowRetry = false,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE public.email_queue
            SET
                status = @status,
                retry_count = retry_count + 1,
                last_error = @last_error,
                updated_at_utc = @now_utc
            WHERE queue_id = @queue_id;
            """;

        var nextStatus = allowRetry
            ? EmailQueueStatusValues.Queued
            : EmailQueueStatusValues.Failed;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("queue_id", queueId);
        cmd.Parameters.AddWithValue("status", nextStatus);
        cmd.Parameters.AddWithValue("last_error", errorMessage);
        cmd.Parameters.AddWithValue("now_utc", _timeProvider.GetUtcNow());

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> CancelUnsentForJobAsync(
        Guid jobId,
        DateOnly? etDate = null,
        CancellationToken cancellationToken = default)
    {
        var sql = etDate.HasValue
            ? """
              UPDATE public.email_queue
              SET status = 'CANCELLED', raw_mime = NULL, updated_at_utc = @now_utc
              WHERE job_id = @job_id
                AND et_date = @et_date
                AND status IN ('QUEUED', 'RELEASE_REQUESTED');
              """
            : """
              UPDATE public.email_queue
              SET status = 'CANCELLED', raw_mime = NULL, updated_at_utc = @now_utc
              WHERE job_id = @job_id
                AND status IN ('QUEUED', 'RELEASE_REQUESTED');
              """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("job_id", jobId);
        cmd.Parameters.AddWithValue("now_utc", _timeProvider.GetUtcNow());
        if (etDate.HasValue)
        {
            cmd.Parameters.Add(new NpgsqlParameter("et_date", NpgsqlDbType.Date) { Value = etDate.Value });
        }

        return await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> StripExpiredSentMimeBodiesAsync(
        DateTimeOffset sentBeforeUtc,
        int batchSize = 1000,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE public.email_queue
            SET raw_mime = NULL, updated_at_utc = @now_utc
            WHERE ctid IN (
                SELECT ctid
                FROM public.email_queue
                WHERE status = 'SENT'
                  AND raw_mime IS NOT NULL
                  AND sent_at_utc <= @sent_before_utc
                LIMIT @batch_size
            );
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("sent_before_utc", sentBeforeUtc);
        cmd.Parameters.AddWithValue("now_utc", _timeProvider.GetUtcNow());
        cmd.Parameters.AddWithValue("batch_size", Math.Max(1, batchSize));

        return await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> MarkExpiredGraceWindowsAsMissedAsync(
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE public.email_queue
            SET status = 'MISSED_WINDOW', updated_at_utc = @now_utc
            WHERE status = 'RELEASE_REQUESTED'
              AND raw_mime IS NULL
              AND release_grace_until_utc IS NOT NULL
              AND release_grace_until_utc <= @as_of_utc;
            """;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("as_of_utc", asOfUtc);
        cmd.Parameters.AddWithValue("now_utc", _timeProvider.GetUtcNow());

        return await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EmailQueueItem>> GetPendingReleaseJobsForSlotAsync(
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        CancellationToken cancellationToken = default) =>
        await _dbContext.EmailQueue
            .AsNoTracking()
            .Where(e => e.EtDate == etDate &&
                        e.TimeSlot == timeSlot.Value &&
                        (e.Status == EmailQueueStatus.Queued || e.Status == EmailQueueStatus.ReleaseRequested) &&
                        e.RawMime != null)
            .OrderBy(e => e.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<EmailHistoryPage> GetUserHistoryAsync(
        Guid userUuid,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var boundedLimit = Math.Clamp(limit, 1, 200);

        var sentStats = await _dbContext.EmailQueue
            .AsNoTracking()
            .Where(e => e.UserUuid == userUuid && e.Status == EmailQueueStatus.Sent)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TotalSent = g.Count(),
                LastSentAtUtc = g.Max(x => x.SentAtUtc)
            })
            .FirstOrDefaultAsync(cancellationToken);

        var items = await _dbContext.EmailQueue
            .AsNoTracking()
            .Where(e => e.UserUuid == userUuid)
            .OrderByDescending(e => e.SentAtUtc ?? e.CreatedAtUtc)
            .Take(boundedLimit)
            .Select(e => new EmailQueueItem
            {
                QueueId = e.QueueId,
                JobId = e.JobId,
                UserUuid = e.UserUuid,
                EtDate = e.EtDate,
                TimeSlot = e.TimeSlot,
                Status = e.Status,
                RecipientEmail = e.RecipientEmail,
                Subject = e.Subject,
                RawMime = null,
                ServiceCount = e.ServiceCount,
                IsDegraded = e.IsDegraded,
                ReleaseAtUtc = e.ReleaseAtUtc,
                ReleaseGraceUntilUtc = e.ReleaseGraceUntilUtc,
                SentAtUtc = e.SentAtUtc,
                SesMessageId = e.SesMessageId,
                RetryCount = e.RetryCount,
                LastError = e.LastError,
                CreatedAtUtc = e.CreatedAtUtc,
                UpdatedAtUtc = e.UpdatedAtUtc
            })
            .ToListAsync(cancellationToken);

        var summary = new EmailHistorySummary(
            TotalSent: sentStats?.TotalSent ?? 0,
            LastSentAtUtc: sentStats?.LastSentAtUtc);

        return new EmailHistoryPage(items, summary);
    }

    private static EmailQueueItem MapRow(NpgsqlDataReader reader) =>
        new()
        {
            QueueId = reader.GetGuid(0),
            JobId = reader.GetGuid(1),
            UserUuid = reader.GetGuid(2),
            EtDate = reader.GetFieldValue<DateOnly>(3),
            TimeSlot = reader.GetString(4),
            Status = EmailQueueStatusValues.FromDatabaseValue(reader.GetString(5)),
            RecipientEmail = reader.GetString(6),
            Subject = reader.GetString(7),
            RawMime = reader.IsDBNull(8) ? null : reader.GetString(8),
            ServiceCount = reader.GetInt32(9),
            IsDegraded = reader.GetBoolean(10),
            ReleaseAtUtc = reader.GetFieldValue<DateTimeOffset>(11),
            ReleaseGraceUntilUtc = reader.IsDBNull(12) ? null : reader.GetFieldValue<DateTimeOffset>(12),
            SentAtUtc = reader.IsDBNull(13) ? null : reader.GetFieldValue<DateTimeOffset>(13),
            SesMessageId = reader.IsDBNull(14) ? null : reader.GetString(14),
            RetryCount = reader.GetInt32(15),
            LastError = reader.IsDBNull(16) ? null : reader.GetString(16),
            CreatedAtUtc = reader.GetFieldValue<DateTimeOffset>(17),
            UpdatedAtUtc = reader.GetFieldValue<DateTimeOffset>(18)
        };
}
