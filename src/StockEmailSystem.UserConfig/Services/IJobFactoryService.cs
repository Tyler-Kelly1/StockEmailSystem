using StockEmailSystem.Domain.Common;
using StockEmailSystem.UserConfig.Contracts;

namespace StockEmailSystem.UserConfig.Services;

public enum JobFactoryErrorKind
{
    None = 0,
    Validation = 1,
    NotFound = 2
}

public sealed record JobFactoryOutcome<T>(
    bool IsSuccess,
    T? Value = default,
    JobFactoryErrorKind ErrorKind = JobFactoryErrorKind.None,
    string? ErrorMessage = null)
{
    public static JobFactoryOutcome<T> Success(T value) => new(true, value);

    public static JobFactoryOutcome<T> ValidationError(string message) =>
        new(false, default, JobFactoryErrorKind.Validation, message);

    public static JobFactoryOutcome<T> NotFound(string message) =>
        new(false, default, JobFactoryErrorKind.NotFound, message);
}

/// <summary>
/// Authenticated per-user JobFactory service enforcing ET 30-minute slot validation,
/// retired-service rules, normalized service_allowed_sources validation, atomic batch Confirm saves,
/// and unsent email_queue cancellation.
/// </summary>
public interface IJobFactoryService
{
    Task<IReadOnlyList<DigestJobDto>> GetJobsForUserAsync(
        Guid userUuid,
        CancellationToken cancellationToken = default);

    Task<JobFactoryOutcome<DigestJobDto>> CreateJobAsync(
        Guid userUuid,
        CreateDigestJobRequest request,
        CancellationToken cancellationToken = default);

    Task<JobFactoryOutcome<DigestJobDto>> ConfirmSaveJobAsync(
        Guid userUuid,
        Guid jobId,
        UpdateDigestJobRequest request,
        CancellationToken cancellationToken = default);

    Task<JobFactoryOutcome<DigestJobDto>> UpdateServiceOrderAsync(
        Guid userUuid,
        Guid jobId,
        UpdateServiceOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<JobFactoryOutcome<bool>> DeleteJobAsync(
        Guid userUuid,
        Guid jobId,
        CancellationToken cancellationToken = default);
}
