using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Signs out agents whose real-time session heartbeat has gone stale so routing stops targeting a client
/// that is no longer connected. Acts as the safety net behind the SignalR disconnect handler.
/// </summary>
public sealed class AgentSessionCleanupJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AgentSessionCleanup";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <inheritdoc/>
    protected override string LockName => ContactCenterJobLocks.Routing;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => ContactCenterJobLocks.Timeout;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AgentSessionCleanupJob>("Contact center agent session cleanup");
        job.Description = LocalizationSource.Create<AgentSessionCleanupJob>("Expires agent sessions whose heartbeat has gone stale and signs the agent out.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var sessionService = serviceProvider.GetRequiredService<IAgentSessionService>();
        var logger = serviceProvider.GetRequiredService<ILogger<AgentSessionCleanupJob>>();

        try
        {
            var expired = await sessionService.ExpireStaleAsync(cancellationToken);

            // A session goes stale when its heartbeat stops: the agent's screen went away without signing out.
            run.AddItems(expired, "expired");

            if (expired > 0 && logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("Expired {Count} stale Contact Center agent session(s).", expired);
            }
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while expiring stale Contact Center agent sessions.");
        }
    }
}
