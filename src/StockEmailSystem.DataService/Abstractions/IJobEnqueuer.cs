namespace StockEmailSystem.DataService.Abstractions;

/// <summary>
/// Decoupled Hangfire enqueue abstraction allowing ControlPlane webhook/reaper/scheduler jobs
/// and stateless JobWorker instances to dispatch work across Hangfire queues ("job-workers" and "control-plane")
/// without direct container-to-container RPC.
/// </summary>
public interface IJobEnqueuer
{
    string EnqueueUserJob(
        Guid jobId,
        DateOnly etDate,
        string timeSlot,
        Guid correlationId,
        bool releaseImmediately = false);

    string EnqueueReleaseSingleJob(
        Guid jobId,
        DateOnly etDate,
        string timeSlot);
}
