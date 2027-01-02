using CrestApps.Core.Support;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Jobs;

/// <summary>
/// Represents the automated activities processor job.
/// </summary>
public sealed class AutomatedActivitiesProcessorJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AutomatedActivitiesProcessor";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMilliseconds(_leaseMilliseconds);

    private const int _leaseMilliseconds = 600_000;
    // The lease is a compile-time attribute argument, so it stays a constant; everything else the pass does is
    // read from options at run time.

    // What became of each activity the pass went through, as counted on its telemetry.
    private const string ResultStarted = "started";
    private const string ResultNotInService = "not_in_service";
    private const string ResultRefused = "refused";
    private const string ResultDeclined = "declined";
    private const string ResultRetryScheduled = "retry_scheduled";
    private const string ResultFailed = "failed";
    private const string ResultDeferred = "deferred";
    private const string ResultExpired = "expired";

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AutomatedActivitiesProcessorJob>("Omnichannel automated activities processor");
        job.Description = LocalizationSource.Create<AutomatedActivitiesProcessorJob>("Processes omnichannel activities.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var options = serviceProvider.GetRequiredService<IOptions<OmnichannelAutomationOptions>>().Value;
        var batchSize = options.ProcessorBatchSize;
        var maxActivitiesPerInvocation = options.MaxActivitiesPerInvocation;
        var maxAttempts = options.MaxProcessingAttempts;
        var retryDelayMinutes = options.RetryDelayMinutes;

        var processors = serviceProvider.GetService<IEnumerable<IOmnichannelProcessor>>()
            .ToDictionary(x => x.Channel, StringComparer.OrdinalIgnoreCase);

        var logger = serviceProvider.GetRequiredService<ILogger<AutomatedActivitiesProcessorJob>>();

        if (processors.Count == 0)
        {
            logger.LogWarning("No omnichannel processors were found. Make sure at least one processor is registered.");

            run.Skip();

            return;
        }

        var session = serviceProvider.GetRequiredService<ISession>();
        var clock = serviceProvider.GetRequiredService<IClock>();

        var now = clock.UtcNow;

        // Stop the run comfortably before the distributed-lock lease can expire. OrchardCore does not cancel a task
        // when its lease elapses, so a run that outlived the lease while still alive could otherwise keep sending
        // after another node had taken over. Stopping at a fraction of the lease keeps this node from handing an
        // uncommitted backlog to a peer; the remaining work is picked up on the next scheduled invocation. The
        // budget is charged against both the expiry pass and the send loop, and is re-checked per item, so a single
        // slow send or expiry cannot overrun it by more than one item.
        var deadline = now.AddMilliseconds(_leaseMilliseconds * 0.6);

        // Each expired activity is saved as it is expired, so this is durable regardless of what the processing loop does.
        var expiredCount = await ExpireNoResponseActivitiesAsync(serviceProvider, run, session, clock, now, deadline, batchSize, maxActivitiesPerInvocation, logger, cancellationToken);

        RecordResult(run, ResultExpired, expiredCount);

        long documentId = 0;
        var processedCount = 0;
        var drained = false;

        // AI calls are placed at the pace the tenant can hold: no more ringing or in progress at once than allowed.
        var maxConcurrentCalls = options.MaxConcurrentAICalls;
        var liveCalls = maxConcurrentCalls > 0
            ? await session.QueryIndex<OmnichannelActivityIndex>(x =>
                    x.InteractionType == ActivityInteractionType.Automated &&
                    x.Channel == OmnichannelConstants.Channels.Phone &&
                    (x.Status == ActivityStatus.AwaitingCustomerAnswer || x.Status == ActivityStatus.InProgress),
                collection: OmnichannelConstants.CollectionName)
                .CountAsync(cancellationToken)
            : 0;

        while (processedCount < maxActivitiesPerInvocation && clock.UtcNow < deadline)
        {
            // Keyset pagination on the monotonically increasing document id. Combining an OFFSET skip with this
            // cursor (as an earlier revision did) advanced the window twice per batch and silently skipped every
            // other page of due activities.
            var activities = await session.Query<OmnichannelActivity, OmnichannelActivityIndex>(x =>
                    (x.Status == ActivityStatus.NotStated || x.Status == ActivityStatus.Scheduled) &&
                    x.InteractionType == ActivityInteractionType.Automated &&
                    x.ScheduledUtc <= now &&
                    x.Channel.IsIn(processors.Keys) &&
                    x.DocumentId > documentId,
                collection: OmnichannelConstants.CollectionName)
                .OrderBy(x => x.DocumentId)
                .Take(batchSize)
                .ListAsync(cancellationToken);

            if (activities.Count == 0)
            {
                drained = true;

                break;
            }

            foreach (var activity in activities)
            {
                // Enforce the wall-clock budget per item, not just per batch. A batch that starts just under the
                // deadline must not run a full page of additional sends past it, or the run could outlive its lease.
                if (clock.UtcNow >= deadline)
                {
                    break;
                }

                documentId = activity.Id;

                var isCall = string.Equals(activity.Channel, OmnichannelConstants.Channels.Phone, StringComparison.OrdinalIgnoreCase);

                if (isCall && maxConcurrentCalls > 0 && liveCalls >= maxConcurrentCalls)
                {
                    // Left due: the next run places it once a call has finished.
                    RecordResult(run, ResultDeferred);

                    continue;
                }

                try
                {
                    var processor = processors[activity.Channel];

                    // A number found dead since the activity was loaded -- by another activity, a lookup or by hand
                    // -- is not called or texted: nobody can answer it. The activity is closed with the reason, so a
                    // report can count it as a dead number rather than as a refusal.
                    if (await IsNotInServiceAsync(serviceProvider, activity, cancellationToken))
                    {
                        var reason = $"The number {activity.PreferredDestination} is known not to be in service, so it was not dialed.";

                        activity.Status = ActivityStatus.Cancelled;
                        activity.CompletedUtc ??= now;
                        activity.TerminalReasonCode = OmnichannelConstants.TerminalReasons.NumberNotInService;
                        activity.Notes = string.IsNullOrWhiteSpace(activity.Notes)
                            ? reason
                            : activity.Notes + Environment.NewLine + reason;

                        await session.SaveAsync(activity, false, collection: OmnichannelConstants.CollectionName, cancellationToken);

                        if (logger.IsEnabled(LogLevel.Information))
                        {
                            logger.LogInformation(
                                "Activity '{ActivityId}' was cancelled instead of started on '{Channel}' because '{PhoneNumber}' is known not to be in service.",
                                activity.ItemId.SanitizeLogValue(),
                                activity.Channel.SanitizeLogValue(),
                                activity.PreferredDestination.SanitizeLogValue());
                        }

                        RecordResult(run, ResultNotInService);

                        continue;
                    }

                    // Asked again here, and not only when the batch was loaded. A batch is loaded once and its
                    // activities come due later -- often hours later, and later still if they are rescheduled --
                    // so the preference read at load time is a statement about the past. Somebody who asks to be
                    // left alone in the meantime is still holding an activity with their number on it, and
                    // nothing between this line and the provider looks at the contact again.
                    var refusal = await ScreenAsync(serviceProvider, activity, cancellationToken);

                    if (refusal is not null)
                    {
                        activity.Status = ActivityStatus.Cancelled;
                        activity.CompletedUtc ??= now;
                        activity.Notes = string.IsNullOrWhiteSpace(activity.Notes)
                            ? refusal
                            : activity.Notes + Environment.NewLine + refusal;

                        await session.SaveAsync(activity, false, collection: OmnichannelConstants.CollectionName, cancellationToken);

                        if (logger.IsEnabled(LogLevel.Information))
                        {
                            logger.LogInformation(
                                "Activity '{ActivityId}' was cancelled instead of started on '{Channel}': {Reason}",
                                activity.ItemId.SanitizeLogValue(),
                                activity.Channel.SanitizeLogValue(),
                                refusal.SanitizeLogValue());
                        }

                        RecordResult(run, ResultRefused);

                        continue;
                    }

                    // The AI Conversation Starting workflows run before the first message: they can set the
                    // variables the conversation starts with, choose its AI profile, or decline it.
                    var starting = await serviceProvider.GetRequiredService<IOmnichannelAIConversationStarting>()
                        .StartingAsync(activity, cancellationToken);

                    if (starting.Declined)
                    {
                        var reason = string.IsNullOrWhiteSpace(starting.DeclineReason)
                            ? "The conversation was declined before it started."
                            : starting.DeclineReason;

                        activity.Status = ActivityStatus.Cancelled;
                        activity.CompletedUtc ??= now;
                        activity.Notes = string.IsNullOrWhiteSpace(activity.Notes)
                            ? reason
                            : activity.Notes + Environment.NewLine + reason;

                        await session.SaveAsync(activity, false, collection: OmnichannelConstants.CollectionName, cancellationToken);

                        if (logger.IsEnabled(LogLevel.Information))
                        {
                            logger.LogInformation(
                                "Activity '{ActivityId}' was declined before it started on '{Channel}': {Reason}",
                                activity.ItemId.SanitizeLogValue(),
                                activity.Channel.SanitizeLogValue(),
                                reason.SanitizeLogValue());
                        }

                        RecordResult(run, ResultDeclined);

                        continue;
                    }

                    await processor.StartAsync(activity, cancellationToken);

                    RecordResult(run, ResultStarted);

                    if (isCall)
                    {
                        liveCalls++;
                    }
                }
                catch (OmnichannelActivityDeferredException ex)
                {
                    // Held back, not failed: the sending address is at its limit or paused. The activity waits for its
                    // turn without spending an attempt, so a large campaign drains at the address's pace instead of
                    // failing everything past the first hour's allowance.
                    activity.ScheduledUtc = ex.RetryAtUtc > now ? ex.RetryAtUtc : now.AddMinutes(1);

                    if (logger.IsEnabled(LogLevel.Debug))
                    {
                        logger.LogDebug(
                            "Activity '{ActivityId}' was held back until {RetryAtUtc}: {Reason}",
                            activity.ItemId.SanitizeLogValue(),
                            activity.ScheduledUtc,
                            ex.Message.SanitizeLogValue());
                    }
                }
                catch (OmnichannelActivityRefusedException ex)
                {
                    // The provider refused the destination for good. Retrying would spend the remaining attempts mailing
                    // or messaging an address that cannot answer, which is exactly what costs a sender its reputation.
                    activity.Status = ActivityStatus.Cancelled;
                    activity.CompletedUtc ??= now;
                    activity.TerminalReasonCode = ex.TerminalReasonCode;
                    activity.Notes = string.IsNullOrWhiteSpace(activity.Notes)
                        ? ex.Message
                        : activity.Notes + Environment.NewLine + ex.Message;

                    if (logger.IsEnabled(LogLevel.Information))
                    {
                        logger.LogInformation(
                            "Activity '{ActivityId}' was cancelled on '{Channel}' because the destination was refused: {Reason}",
                            activity.ItemId.SanitizeLogValue(),
                            activity.Channel.SanitizeLogValue(),
                            ex.Message.SanitizeLogValue());
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "An error occurred while processing the activity with id '{ActivityId}'", activity.ItemId);
                    run.ReportError(ex);

                    // Persist a failure transition so the activity leaves the due set. Without it a permanently
                    // failing activity (for example a misconfigured automated inventory load) would re-match the due
                    // query on every invocation and consume one of the bounded per-invocation slots forever,
                    // eventually starving all healthy outbound work. ProcessingAttempts is an internal counter that
                    // starts at zero and is never projected from the contact-center work state, so this transition
                    // cannot be reset (and cannot corrupt the routing-owned Attempts field or its reports).
                    activity.ProcessingAttempts++;

                    if (activity.ProcessingAttempts >= maxAttempts)
                    {
                        activity.Status = ActivityStatus.Failed;

                        if (string.IsNullOrWhiteSpace(activity.Notes))
                        {
                            activity.Notes = "The automated activity failed after exhausting the maximum number of processing attempts.";
                        }

                        RecordResult(run, ResultFailed);
                    }
                    else
                    {
                        activity.ScheduledUtc = now.AddMinutes(retryDelayMinutes * activity.ProcessingAttempts);

                        RecordResult(run, ResultRetryScheduled);
                    }
                }

                await session.SaveAsync(activity, false, collection: OmnichannelConstants.CollectionName, cancellationToken);
                processedCount++;
            }

            // Commit each batch so processed activities are durably marked before the next batch is sent. These
            // sends are not individually idempotent, so the commit boundary — together with the per-item wall-clock
            // budget above that stops the run before its lease can expire — keeps a still-running node from handing
            // an uncommitted backlog to a peer. If this node is instead killed mid-batch, only the single uncommitted
            // in-flight batch (at most batchSize) is re-sent by the node that acquires the lock next, rather than
            // the whole backlog.
            await session.SaveChangesAsync(cancellationToken);
        }

        // The run stopped at its own time or item budget, so due work may be waiting for the next run.
        if (!drained)
        {
            run.BudgetExceeded();
        }
    }

    private static void RecordResult(MeasuredTaskRun run, string result, long count = 1)
    {
        run.AddItems(count, result);
    }

    private static async Task<int> ExpireNoResponseActivitiesAsync(
        IServiceProvider serviceProvider,
        MeasuredTaskRun run,
        ISession session,
        IClock clock,
        DateTime now,
        DateTime deadline,
        int batchSize,
        int maxActivitiesPerInvocation,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var subjectFlowSettingsService = serviceProvider.GetRequiredService<ISubjectFlowSettingsService>();

        var configuredFlowSettings = await subjectFlowSettingsService.GetConfiguredFlowSettingsAsync(cancellationToken);

        // Only subjects whose flow defines a no-response timeout can ever expire here. Restricting the query to those
        // subject types keeps no-timeout conversations (which this pass never transitions) out of the candidate set
        // entirely, so they can neither occupy the head of the query and starve activities that can actually expire
        // nor have their user-visible ScheduledUtc rewritten with a sentinel to force them out.
        var timeoutSubjectTypes = configuredFlowSettings
            .Where(OmnichannelAutomationHelper.HasNoResponseTimeout)
            .Select(settings => settings.SubjectContentType)
            .Where(subjectContentType => !string.IsNullOrEmpty(subjectContentType))
            .ToArray();

        if (timeoutSubjectTypes.Length == 0)
        {
            return 0;
        }

        long documentId = 0;
        var processedCount = 0;
        var expiredCount = 0;

        while (processedCount < maxActivitiesPerInvocation && clock.UtcNow < deadline)
        {
            // Keyset pagination so a large expiry backlog drains over successive batches without an OFFSET skip.
            var expiredActivities = await session.Query<OmnichannelActivity, OmnichannelActivityIndex>(x =>
                    x.Status == ActivityStatus.AwaitingCustomerAnswer &&
                    x.InteractionType == ActivityInteractionType.Automated &&
                    x.ScheduledUtc <= now &&
                    x.SubjectContentType.IsIn(timeoutSubjectTypes) &&
                    x.DocumentId > documentId,
                    collection: OmnichannelConstants.CollectionName)
                .OrderBy(x => x.DocumentId)
                .Take(batchSize)
                .ListAsync(cancellationToken);

            if (expiredActivities.Count == 0)
            {
                break;
            }

            foreach (var activity in expiredActivities)
            {
                // Share the run's wall-clock budget with the send loop so the expiry pass cannot consume it all.
                if (clock.UtcNow >= deadline)
                {
                    break;
                }

                documentId = activity.Id;
                processedCount++;

                try
                {
                    if (!await ExpireAsync(serviceProvider, activity.ItemId, now, cancellationToken))
                    {
                        continue;
                    }

                    expiredCount++;

                    if (logger.IsEnabled(LogLevel.Information))
                    {
                        logger.LogInformation("Automated activity '{ActivityId}' failed because the contact did not respond before the configured timeout.", activity.ItemId);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // It is still due, so the next run tries it again. The others, and the sends after them, go on.
                    logger.LogError(ex, "The automated activity '{ActivityId}' could not be closed after its contact did not respond.", activity.ItemId);
                    run.ReportError(ex);
                }
            }
        }

        return expiredCount;
    }

    // The jobs that follow up on quiet contacts, or answer them, change the same activities at the same time. So each one
    // is read again and saved with a concurrency check, in a session of its own, and neither side undoes the other's save.
    private static async Task<bool> ExpireAsync(IServiceProvider serviceProvider, string activityId, DateTime now, CancellationToken cancellationToken)
    {
        var expired = false;

        await ScopedWork.RunUntilSavedAsync(serviceProvider, async services =>
        {
            expired = false;

            var session = services.GetRequiredService<ISession>();
            var activity = await session.Query<OmnichannelActivity, OmnichannelActivityIndex>(x => x.ItemId == activityId, collection: OmnichannelConstants.CollectionName)
                .FirstOrDefaultAsync(cancellationToken);

            // Answered, or given more time by a follow-up, since it was listed.
            if (activity is not { Status: ActivityStatus.AwaitingCustomerAnswer } || activity.ScheduledUtc > now)
            {
                return;
            }

            activity.Status = ActivityStatus.Failed;

            if (string.IsNullOrWhiteSpace(activity.Notes))
            {
                activity.Notes = BuildNoResponseNote(activity.Channel);
            }

            await session.SaveAsync(activity, checkConcurrency: true, collection: OmnichannelConstants.CollectionName, cancellationToken);
            expired = true;
        });

        return expired;
    }

    /// <summary>
    /// Builds the note left on an automated activity the no-response timeout failed. The timeout fails automated
    /// conversations on every channel, so the note names the activity's own channel rather than always saying SMS.
    /// </summary>
    /// <param name="channel">The activity's channel.</param>
    /// <returns>The note.</returns>
    internal static string BuildNoResponseNote(string channel)
    {
        if (string.IsNullOrWhiteSpace(channel))
        {
            return "The automated activity failed because the contact stopped responding.";
        }

        // SMS is an abbreviation and stays in capitals; other channel names read as ordinary words in the sentence.
        var name = string.Equals(channel, OmnichannelConstants.Channels.Sms, StringComparison.OrdinalIgnoreCase)
            ? OmnichannelConstants.Channels.Sms
            : channel.Trim().ToLowerInvariant();

        return $"The automated {name} activity failed because the contact stopped responding.";
    }

    /// <summary>
    /// Whether the contact this activity is for has since asked not to be reached on its channel.
    /// </summary>
    /// <remarks>
    /// An activity with no contact is nobody's preference to state, so it proceeds. A contact that can no longer
    /// be found proceeds too: a deleted record is not a request to be left alone, and the activity still carries
    /// the destination it was loaded with.
    /// </remarks>
    /// <summary>
    /// The reason this activity may not be placed, or <see langword="null"/> when it may.
    /// </summary>
    /// <remarks>
    /// Two questions, asked in the cheap order. Whether the person has asked to be left alone is answered from
    /// the contact we already have to load; whether anything else forbids the call -- a national registry, the
    /// hour in their region -- is answered by whichever screeners the tenant has registered, and may cost a
    /// network round trip.
    /// </remarks>
    private static async Task<string> ScreenAsync(
        IServiceProvider serviceProvider,
        OmnichannelActivity activity,
        CancellationToken cancellationToken)
    {
        if (await HasOptedOutAsync(serviceProvider, activity, cancellationToken))
        {
            return "The contact has asked not to be reached on this channel.";
        }

        var screeners = serviceProvider.GetServices<IAutomatedActivityScreener>()
            .Where(screener => string.Equals(screener.Channel, activity.Channel, StringComparison.OrdinalIgnoreCase));

        foreach (var screener in screeners)
        {
            var result = await screener.ScreenAsync(activity, cancellationToken);

            if (!result.IsAllowed)
            {
                // The first refusal settles it. Asking the rest would not change the outcome and each one may
                // cost a call to somebody else's service.
                return string.IsNullOrWhiteSpace(result.Description)
                    ? result.Reason ?? "The call was refused by screening."
                    : result.Description;
            }
        }

        return null;
    }

    private static async Task<bool> IsNotInServiceAsync(
        IServiceProvider serviceProvider,
        OmnichannelActivity activity,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(activity.PreferredDestination) ||
            activity.Channel is not (OmnichannelConstants.Channels.Phone or OmnichannelConstants.Channels.Sms))
        {
            return false;
        }

        var notInServiceNumbers = serviceProvider.GetService<INotInServiceNumberService>();

        return notInServiceNumbers is not null &&
            await notInServiceNumbers.IsNotInServiceAsync(activity.PreferredDestination, cancellationToken);
    }

    private static async Task<bool> HasOptedOutAsync(
        IServiceProvider serviceProvider,
        OmnichannelActivity activity,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(activity.ContactContentItemId))
        {
            return false;
        }

        var contentManager = serviceProvider.GetRequiredService<IContentManager>();

        // Latest rather than published: an opt-out recorded but not yet published is still an opt-out, and the
        // question here is whether anybody has told us to stop -- not whether the record has been approved.
        var contact = await contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Latest);

        return OmnichannelHelper.HasOptedOut(contact, activity.Channel);
    }
}
