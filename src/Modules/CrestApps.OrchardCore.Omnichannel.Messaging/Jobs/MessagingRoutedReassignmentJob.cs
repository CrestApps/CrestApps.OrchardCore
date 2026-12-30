using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Jobs;

/// <summary>
/// Periodically returns routed (push-assigned) conversations that the assigned agent has not picked up
/// within the grace window to their queue's shared pool, so a message never stalls in one inbox. The sweep is a
/// no-op when there are no unpicked routed conversations.
/// </summary>
public sealed class MessagingRoutedReassignmentJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "MessagingRoutedReassignment";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <inheritdoc/>
    protected override string LockName => MessagingJobLocks.Conversations;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => MessagingJobLocks.Timeout;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<MessagingRoutedReassignmentJob>("Messaging routed reassignment");
        job.Description = LocalizationSource.Create<MessagingRoutedReassignmentJob>("Returns unpicked routed conversations to their queue pool so another agent can take them.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var reassignmentService = serviceProvider.GetRequiredService<IMessagingRoutedReassignmentService>();
        var logger = serviceProvider.GetRequiredService<ILogger<MessagingRoutedReassignmentJob>>();

        try
        {
            run.AddItems(await reassignmentService.ReassignStaleAsync(cancellationToken), "reassigned");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while reassigning stale routed conversations.");
            run.ReportError(ex);
        }
    }
}
