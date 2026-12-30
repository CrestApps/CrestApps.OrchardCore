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
/// Re-drives the automated email conversations whose AI reply was lost before it was sent.
/// </summary>
public sealed class AutomatedConversationRecoveryJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AutomatedConversationRecovery";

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
        job.Title = LocalizationSource.Create<AutomatedConversationRecoveryJob>("Automated email owed-reply recovery");
        job.Description = LocalizationSource.Create<AutomatedConversationRecoveryJob>("Re-drives automated email conversations whose AI reply was lost before it was sent.");
        job.Schedule = "*/10 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var recovery = serviceProvider.GetRequiredService<AutomatedOwedReplyRecovery>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var logger = serviceProvider.GetRequiredService<ILogger<AutomatedConversationRecoveryJob>>();

        try
        {
            // Stop well before the lease ends; whatever is left is picked up by the next run.
            await recovery.RecoverAsync(clock.UtcNow.AddMilliseconds(LeaseMilliseconds * 0.6), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Recovering owed automated email replies failed.");
            run.ReportError(ex);
        }
    }
}
