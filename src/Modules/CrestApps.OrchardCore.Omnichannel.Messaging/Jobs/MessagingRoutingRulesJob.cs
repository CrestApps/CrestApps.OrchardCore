using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services.RoutingRules;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Jobs;

/// <summary>
/// Tries the routing rules again, every minute, on conversations nobody owns whose contact is still waiting for a person.
/// </summary>
public sealed class MessagingRoutingRulesJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "MessagingRoutingRules";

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
        job.Title = LocalizationSource.Create<MessagingRoutingRulesJob>("Messaging routing rules");
        job.Description = LocalizationSource.Create<MessagingRoutingRulesJob>("Assigns waiting messaging conversations nobody owns to agents through the routing rules.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var sweep = serviceProvider.GetRequiredService<MessagingRoutingRulesSweep>();
        var logger = serviceProvider.GetRequiredService<ILogger<MessagingRoutingRulesJob>>();

        try
        {
            run.AddItems(await sweep.RouteWaitingAsync(cancellationToken), "assigned");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while assigning waiting conversations through the routing rules.");
            run.ReportError(ex);
        }
    }
}
