using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Voice.Jobs;

/// <summary>
/// Concludes automated voice calls whose end the provider never reported.
/// </summary>
/// <remarks>
/// The Contact Center's orphaned-activity recovery deliberately leaves automated calls alone -- they carry none of
/// the reservations and interactions it reads -- so a lost hangup left an automated call in progress for good, and
/// the lead behind it was skipped by every later load as already having an open activity. See
/// <see cref="StrandedVoiceCallPolicy"/> for when a call is taken as over.
/// </remarks>
public sealed class StrandedVoiceCallRecoveryJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "StrandedVoiceCallRecovery";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => AIConversationJobLocks.Expiration;

    /// <inheritdoc/>
    protected override string LockName => AIConversationJobLocks.Conversations;

    /// <inheritdoc/>
    protected override bool TakesTurns => true;

    private const int MaxCallsPerRun = 50;

    // An AI model reviews each concluded call when the run ends, one after the other and still under the lock, so a run
    // concludes only as many as fit in the time the lock lasts. The next one goes on with the rest.
    private const int MaxConcludedPerRun = 10;

    private static readonly ActivityStatus[] _openCallStatuses =
    [
        ActivityStatus.AwaitingCustomerAnswer,
        ActivityStatus.InProgress,
    ];

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<StrandedVoiceCallRecoveryJob>("Stranded automated voice call recovery");
        job.Description = LocalizationSource.Create<StrandedVoiceCallRecoveryJob>("Concludes automated voice calls whose end the telephony provider never reported.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var session = serviceProvider.GetRequiredService<ISession>();
        var promptStore = serviceProvider.GetRequiredService<IAIChatSessionPromptStore>();
        var loop = serviceProvider.GetRequiredService<IVoiceAgentConversationLoop>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var logger = serviceProvider.GetRequiredService<ILogger<StrandedVoiceCallRecoveryJob>>();

        var now = clock.UtcNow;
        var phone = OmnichannelConstants.Channels.Phone;

        // A call handed to a person is the Contact Center's from then on, and is left out entirely.
        var candidates = await session
            .Query<OmnichannelActivity, OmnichannelActivityIndex>(
                index => index.Status.IsIn(_openCallStatuses) &&
                    index.InteractionType == ActivityInteractionType.Automated &&
                    index.Channel == phone &&
                    !index.AiEscalated,
                collection: OmnichannelConstants.CollectionName)
            .OrderBy(index => index.Id)
            .Take(MaxCallsPerRun)
            .ListAsync(cancellationToken);

        var concluded = 0;
        var failed = 0;

        // A full page means there may be more stranded calls than one run takes on.
        if (candidates.Count >= MaxCallsPerRun)
        {
            run.BudgetExceeded();
        }

        foreach (var activity in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (concluded >= MaxConcludedPerRun)
            {
                run.BudgetExceeded();

                break;
            }

            try
            {
                DateTime? dialedUtc = activity.TryGet<AutomatedVoiceCallDial>(out var dial) ? dial.DialedUtc : null;
                DateTime? lastTurnUtc = null;

                if (!string.IsNullOrWhiteSpace(activity.AISessionId))
                {
                    var prompts = await promptStore.GetPromptsAsync(activity.AISessionId);

                    if (prompts is { Count: > 0 })
                    {
                        lastTurnUtc = prompts.Max(prompt => prompt.CreatedUtc);
                    }
                }

                if (!StrandedVoiceCallPolicy.IsStranded(now, dialedUtc, lastTurnUtc, activity.CreatedUtc, activity.ScheduledUtc))
                {
                    continue;
                }

                if (await loop.ConcludeStrandedCallAsync(activity.ItemId, cancellationToken))
                {
                    concluded++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                logger.LogError(ex, "Failed to recover stranded AI voice activity '{ActivityId}'.", activity.ItemId.SanitizeLogValue());
                run.ReportError(ex);
            }
        }

        run.AddItems(concluded, "concluded");
        run.AddItems(failed, "failed");

        if (concluded > 0 && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Concluded {Count} automated voice call(s) whose end was never reported.", concluded);
        }
    }
}
