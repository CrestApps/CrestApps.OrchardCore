using OrchardCore.Jobs;
using OrchardCore.Jobs.Models;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// Keeps the runs that were asked for, and runs none of them. The name of a run asked for by its type is the
/// name of the type.
/// </summary>
internal sealed class RecordingJobManager : IJobManager
{
    public List<(string JobName, object Parameters, JobRequest Request)> Requests { get; } = [];

    public Task<JobRun> EnqueueAsync(string jobName, object parameters = null, Action<JobRequest> configure = null)
    {
        var request = new JobRequest();
        configure?.Invoke(request);
        Requests.Add((jobName, parameters, request));

        return Task.FromResult(new JobRun { JobName = jobName });
    }

    public Task<JobRun> EnqueueAsync<TJob>(object parameters = null, Action<JobRequest> configure = null)
        where TJob : class, IJob
        => EnqueueAsync(typeof(TJob).Name, parameters, configure);

    public Task<JobRun> GetAsync(string runId)
        => throw new NotSupportedException();

    public Task<JobRun> FindActiveAsync(string jobName, string deduplicationKey)
        => throw new NotSupportedException();

    public Task<JobRun> FindLastAsync(string jobName, string deduplicationKey)
        => throw new NotSupportedException();

    public Task<IReadOnlyList<JobRun>> ListChildrenAsync(string parentRunId)
        => throw new NotSupportedException();

    public Task<bool> CancelAsync(string runId, string canceledBy = null)
        => throw new NotSupportedException();

    public Task<JobRun> RerunAsync(string runId, string triggeredBy = null)
        => throw new NotSupportedException();

    public Task<bool> DeleteAsync(string runId)
        => throw new NotSupportedException();
}
