using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Automation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Email.Jobs;

/// <summary>
/// Sends the campaign cadence's follow-up emails to automated email contacts who stopped answering, within business hours.
/// </summary>
public sealed class AutomatedConversationFollowUpJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AutomatedConversationFollowUp";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMilliseconds(LeaseMilliseconds);

    /// <inheritdoc/>
    protected override string LockName => AIConversationJobLocks.Conversations;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => AIConversationJobLocks.Timeout;

    private const int LeaseMilliseconds = 300_000;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AutomatedConversationFollowUpJob>("Automated email follow-ups");
        job.Description = LocalizationSource.Create<AutomatedConversationFollowUpJob>("Sends follow-up emails to automated email contacts who have gone quiet, on the campaign's cadence and within business hours.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var followUps = serviceProvider.GetRequiredService<AutomatedFollowUpService>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var logger = serviceProvider.GetRequiredService<ILogger<AutomatedConversationFollowUpJob>>();

        try
        {
            await followUps.SendDueAsync(clock.UtcNow.AddMilliseconds(LeaseMilliseconds * 0.6), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Sending automated email follow-ups failed.");
            run.ReportError(ex);
        }
    }
}
