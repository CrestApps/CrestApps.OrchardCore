using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Mailbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Jobs;

/// <summary>
/// Reads, every minute, the mailbox of each email address that receives its mail over IMAP, for the mail hosts that
/// cannot post inbound mail to a webhook.
/// </summary>
public sealed class EmailMailboxJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "EmailMailbox";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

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
        job.Title = LocalizationSource.Create<EmailMailboxJob>("Email mailbox reader");
        job.Description = LocalizationSource.Create<EmailMailboxJob>("Receives new mail from the mailboxes of the email addresses that read their mailbox over IMAP.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var poller = serviceProvider.GetRequiredService<IEmailMailboxPoller>();
        var logger = serviceProvider.GetRequiredService<ILogger<EmailMailboxJob>>();

        try
        {
            await poller.PollAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Reading the email mailboxes failed.");
            run.ReportError(ex);
        }
    }
}
