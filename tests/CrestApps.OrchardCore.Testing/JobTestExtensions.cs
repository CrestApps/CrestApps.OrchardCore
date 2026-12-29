using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrchardCore.Jobs;
using OrchardCore.Jobs.Models;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// Runs jobs in tests, without a schedule or the queue of Orchard Core.
/// </summary>
public static class JobTestExtensions
{
    /// <summary>
    /// Runs a job to its end.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="serviceProvider">The services of the run. A local lock is supplied when it has no distributed lock.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <param name="parameters">The parameters of the run, if the job has any.</param>
    /// <returns>The context the job ran with, which holds what it logged and its result.</returns>
    public static async Task<TestJobExecutionContext> RunAsync(this IJob job, IServiceProvider serviceProvider, CancellationToken cancellationToken, object parameters = null)
    {
        var context = new TestJobExecutionContext(serviceProvider);
        context.Run.Parameters = parameters is null ? null : JObject.FromObject(parameters);

        await job.ExecuteAsync(context, cancellationToken);

        return context;
    }

    /// <summary>
    /// Gets the jobs that were registered in a service collection.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The descriptors of the jobs.</returns>
    public static IReadOnlyCollection<JobDescriptor> GetJobs(this IServiceCollection services)
    {
        var options = new JobOptions();

        foreach (var configure in services.Select(descriptor => descriptor.ImplementationInstance).OfType<IConfigureOptions<JobOptions>>())
        {
            configure.Configure(options);
        }

        return [.. options.Jobs.Values];
    }

    /// <summary>
    /// Runs a job a feature of the tenant registered, by the name of its type.
    /// </summary>
    /// <param name="serviceProvider">The services of the tenant.</param>
    /// <param name="typeName">The name of the type of the job.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The context the job ran with, which holds what it logged and its result.</returns>
    public static Task<TestJobExecutionContext> RunJobAsync(this IServiceProvider serviceProvider, string typeName, CancellationToken cancellationToken)
    {
        var descriptor = serviceProvider.GetRequiredService<IOptions<JobOptions>>().Value.Jobs.Values.Single(job => job.JobType.Name == typeName);

        return ((IJob)ActivatorUtilities.CreateInstance(serviceProvider, descriptor.JobType)).RunAsync(serviceProvider, cancellationToken);
    }
}

/// <summary>
/// The context of a job a test runs. It keeps what the job logged and its result.
/// </summary>
public sealed class TestJobExecutionContext : JobExecutionContext
{
    public TestJobExecutionContext(IServiceProvider serviceProvider)
    {
        ServiceProvider = serviceProvider.GetService<IDistributedLock>() is null
            ? new LockingServiceProvider(serviceProvider)
            : serviceProvider;
    }

    public override JobRun Run { get; } = new();

    public override IServiceProvider ServiceProvider { get; }

    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public object Result { get; private set; }

    public override void Log(LogLevel level, string message)
        => Entries.Add((level, message));

    public override void ReportProgress(int? percent, string message = null)
    {
    }

    public override void SetResult(object result)
        => Result = result;

    public override Task<JobRun> EnqueueChildAsync(string jobName, object parameters = null, Action<JobRequest> configure = null)
        => throw new NotSupportedException("A job that a test runs directly can't queue child runs.");

    private sealed class LockingServiceProvider : IServiceProvider
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly LocalLock _lock = new(NullLogger<LocalLock>.Instance);

        public LockingServiceProvider(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public object GetService(Type serviceType)
            => serviceType == typeof(IDistributedLock) ? _lock : _serviceProvider.GetService(serviceType);
    }
}
