using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Jobs;

/// <summary>
/// Re-attempts outbound messages the provider refused. The send an agent makes is still tried inside their request so
/// the composer answers immediately, but a provider that is briefly unreachable no longer costs them the
/// message: it stays queued and this pass retries it on a widening schedule until it is accepted or the schedule
/// is exhausted.
/// </summary>
public sealed class MessagingOutboxJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "MessagingOutbox";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<MessagingOutboxJob>("Messaging outbound outbox");
        job.Description = LocalizationSource.Create<MessagingOutboxJob>("Retries outbound messages, on every channel, that a provider refused, on a widening backoff schedule.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var outbox = serviceProvider.GetRequiredService<IMessagingOutbox>();
        var logger = serviceProvider.GetRequiredService<ILogger<MessagingOutboxJob>>();

        try
        {
            run.AddItems(await outbox.DispatchDueAsync(cancellationToken), "accepted");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while retrying queued outbound messages.");
            run.ReportError(ex);
        }
    }
}
