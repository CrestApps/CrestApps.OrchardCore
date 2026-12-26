using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Jobs;

/// <summary>
/// Periodically hands queued broadcasts to the outreach engine, which sends each recipient the message on their own and
/// keeps its progress, so a restart resumes without re-sending. The sweep is a no-op when no broadcast is waiting.
/// </summary>
public sealed class MessagingBroadcastJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "MessagingBroadcast";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<MessagingBroadcastJob>("Messaging broadcast fan-out");
        job.Description = LocalizationSource.Create<MessagingBroadcastJob>("Starts sending queued broadcasts through the outreach engine; each recipient gets the message on their own, and a conversation opens when one replies.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var broadcastService = serviceProvider.GetRequiredService<IMessagingBroadcastService>();
        var logger = serviceProvider.GetRequiredService<ILogger<MessagingBroadcastJob>>();

        try
        {
            await broadcastService.ProcessPendingAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while processing broadcasts.");
            run.ReportError(ex);
        }
    }
}
