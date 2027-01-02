using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Telemetry;
using CrestApps.OrchardCore.Omnichannel.Sms.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Locking;
using OrchardCore.Modules;
using OrchardCore.Sms;
using YesSql;

namespace CrestApps.OrchardCore.Omnichannel.Sms.Jobs;

/// <summary>
/// Proactively re-engages automated SMS contacts who have gone quiet, when the loading campaign enabled it.
/// </summary>
/// <remarks>
/// When a contact does not reply for longer than the configured silence window, this job sends an AI-composed
/// follow-up to invite a response, up to the configured maximum. Every send here is background-initiated, so it is
/// gated by the campaign's business-hours calendar evaluated in the contact's local time zone — we never nudge a
/// contact after hours. (A live reply to a contact who is actively messaging goes through the inbound webhook, not
/// this job, and is never gated.) The per-conversation lock and the single-active-generation registry are honored so
/// a nudge can never collide with a live reply.
/// </remarks>
public sealed class SmsReEngagementJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "SmsReEngagement";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => AIConversationJobLocks.Expiration;

    /// <inheritdoc/>
    protected override string LockName => AIConversationJobLocks.Conversations;

    /// <inheritdoc/>
    protected override bool TakesTurns => true;

    private const int _batchSize = 100;
    private const int _maxConversationsPerInvocation = 200;

    private const string ReEngagementSystemPromptPrefix =
        """
        You are the sales agent in an ongoing SMS conversation with a customer who has not replied to your last message.
        Write a brief, friendly follow-up that re-engages them and invites a response. Follow this guidance from the
        campaign:
        """;

    private const string ReEngagementSystemPromptSuffix =
        """
        Keep it short (one or two sentences), natural, and do not repeat your previous message word for word. Reply with
        only the message text to send — no preamble, quotes, or labels.
        """;

    private static string BuildReEngagementSystemMessage(string guidance)
        => string.IsNullOrWhiteSpace(guidance)
            ? $"{ReEngagementSystemPromptPrefix}\n{ReEngagementSystemPromptSuffix}"
            : $"{ReEngagementSystemPromptPrefix} {guidance.Trim()}\n{ReEngagementSystemPromptSuffix}";

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<SmsReEngagementJob>("Automated SMS re-engagement");
        job.Description = LocalizationSource.Create<SmsReEngagementJob>("Sends follow-up messages to automated SMS contacts who have gone quiet, within business hours.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<SmsReEngagementJob>>();

        var session = serviceProvider.GetRequiredService<ISession>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var conversationGate = serviceProvider.GetRequiredService<IAutomatedConversationGate>();

        var deadline = clock.UtcNow.Add(AIConversationJobLocks.Expiration * 0.6);

        long documentId = 0;
        var processedCount = 0;

        while (processedCount < _maxConversationsPerInvocation && clock.UtcNow < deadline)
        {
            var activities = await session.Query<OmnichannelActivity, OmnichannelActivityIndex>(x =>
                    x.Status == ActivityStatus.AwaitingCustomerAnswer &&
                    x.InteractionType == ActivityInteractionType.Automated &&
                    x.Channel == OmnichannelConstants.Channels.Sms &&
                    x.DocumentId > documentId,
                    collection: OmnichannelConstants.CollectionName)
                .OrderBy(x => x.DocumentId)
                .Take(_batchSize)
                .ListAsync(cancellationToken);

            if (activities.Count == 0)
            {
                break;
            }

            foreach (var activity in activities)
            {
                if (clock.UtcNow >= deadline)
                {
                    // The rest waits for the next run; the outer loop stops on the same deadline.
                    run.BudgetExceeded();

                    break;
                }

                documentId = activity.Id;
                processedCount++;

                if (!CanBeFollowedUp(activity))
                {
                    continue;
                }

                try
                {
                    string result = null;

                    // In a session of its own, saved before the next text goes out: a conflict on one conversation never
                    // loses what was sent to the others, which the next run would then text again.
                    await ScopedWork.RunAsync(serviceProvider, async services =>
                        result = await TryReEngageAsync(services, activity, clock, conversationGate, logger, cancellationToken));

                    // Conversations that are not due are not counted: every quiet conversation is checked every run.
                    if (result is not null)
                    {
                        run.AddItems(1, result);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Failed to re-engage the automated SMS contact for Activity {ActivityId}.", activity.ItemId.SanitizeLogValue());
                    run.ReportError(ex);
                    run.AddItems(1, MessagingTelemetry.ResultError);
                }
            }
        }

        if (processedCount >= _maxConversationsPerInvocation)
        {
            run.BudgetExceeded();
        }
    }

    private static bool CanBeFollowedUp(OmnichannelActivity activity)
        => !string.IsNullOrWhiteSpace(activity.CadenceId) &&
            !string.IsNullOrWhiteSpace(activity.AISessionId) &&
            !string.IsNullOrEmpty(activity.ChannelEndpointId);

    // Returns what became of the conversation's nudge, from MessagingTelemetry.ReEngagementResults, or null when it
    // is not due one. The services are of a scope of the conversation's own; the activity is as the run listed it.
    private static async Task<string> TryReEngageAsync(
        IServiceProvider services,
        OmnichannelActivity activity,
        IClock clock,
        IAutomatedConversationGate conversationGate,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var chatSessionManager = services.GetRequiredService<IAIChatSessionManager>();
        var promptStore = services.GetRequiredService<IAIChatSessionPromptStore>();
        var contentManager = services.GetRequiredService<IContentManager>();
        var optOutResolver = services.GetRequiredService<IContactOptOutResolver>();

        // Without the business hours feature the gate is the always-open default, so no nudge is held back.
        var businessHoursGate = services.GetRequiredService<IBusinessHoursGate>();

        var cadence = await services.GetRequiredService<ICatalog<Cadence>>().FindByIdAsync(activity.CadenceId, cancellationToken);

        // No schedule, disabled, or already past its last step: nothing more to send. The step count caps the nudges.
        if (cadence is null ||
            !cadence.Enabled ||
            cadence.Steps is not { Count: > 0 } ||
            activity.ReEngagementAttempts >= cadence.Steps.Count)
        {
            return null;
        }

        var step = cadence.Steps[activity.ReEngagementAttempts];

        // A live inbound is composing a reply for this conversation right now; the customer is active, so leave it.
        if (conversationGate.IsGenerating(activity.AISessionId))
        {
            return MessagingTelemetry.ReEngagementResults.Busy;
        }

        var chatSession = await chatSessionManager.FindByIdAsync(activity.AISessionId, cancellationToken);

        if (chatSession is null)
        {
            return null;
        }

        var prompts = (await promptStore.GetPromptsAsync(chatSession.SessionId))
            .Where(x => !x.IsGeneratedPrompt)
            .ToList();

        // A nudge is only warranted when we are the ones waiting on the customer: the last message must be ours. If
        // the last message is the customer's, a reply is owed instead (handled by the live path / recovery), not a nudge.
        var lastPrompt = prompts.LastOrDefault();

        if (lastPrompt is null || lastPrompt.Role != ChatRole.Assistant)
        {
            return null;
        }

        var now = clock.UtcNow;

        // The silence threshold for THIS nudge is the current step's DelayMinutes. Because our last message time
        // (session LastActivityUtc) is updated on every send — the opening and each nudge — this measures the gap since
        // the previous outbound, so successive steps space nudges out and the number of steps caps the total.
        if (step.DelayMinutes <= 0 ||
            chatSession.LastActivityUtc > now.AddMinutes(-step.DelayMinutes))
        {
            return null;
        }

        var endpoint = await services.GetRequiredService<ICatalog<OmnichannelChannelEndpoint>>().FindByIdAsync(activity.ChannelEndpointId, cancellationToken);

        if (endpoint is null ||
            !string.Equals(endpoint.Channel, activity.Channel, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(endpoint.Value))
        {
            return null;
        }

        // Resolve the contact's local time zone so business hours are evaluated where the customer actually is.
        string contactTimeZoneId = null;
        var contact = await contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Latest);

        if (contact is not null)
        {
            contactTimeZoneId = contact.Get<OmnichannelContactPart>(nameof(OmnichannelContactPart))?.TimeZoneId;
        }

        // A follow-up is a message like any other, and this job never asked whether it was still welcome. The
        // conversation it is reviving began when the contact was willing to hear from us; somebody who has since
        // said stop is exactly the person a cadence would otherwise keep messaging, on a schedule, for days. Asked
        // of everybody reachable at the number, because a stop said on another record that holds it is theirs too.
        if (await optOutResolver.HasOptedOutAsync(contact, activity.Channel, cancellationToken) ||
            await optOutResolver.HasAddressOptedOutAsync(activity.Channel, activity.PreferredDestination, cancellationToken))
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("Skipping SMS re-engagement for Activity {ActivityId}: the contact has opted out of text messages.", activity.ItemId.SanitizeLogValue());
            }

            return MessagingTelemetry.ReEngagementResults.OptedOut;
        }

        // Every send here is background-initiated, so it must respect business hours. An activity that names a
        // calendar nothing can evaluate — the business-hours feature is off, or the calendar was deleted — is
        // declined rather than nudged, because the alternative is an after-hours message sent on the strength of
        // a calendar nobody can read.
        if (!string.IsNullOrWhiteSpace(activity.BusinessHoursCalendarId))
        {
            var calendars = await businessHoursGate.GetCalendarOptionsAsync(cancellationToken);

            if (!calendars.Any(calendar => string.Equals(calendar.Id, activity.BusinessHoursCalendarId, StringComparison.OrdinalIgnoreCase)))
            {
                if (logger.IsEnabled(LogLevel.Debug))
                {
                    logger.LogDebug("Skipping SMS re-engagement for Activity {ActivityId}: its business-hours calendar cannot be evaluated.", activity.ItemId.SanitizeLogValue());
                }

                return MessagingTelemetry.ReEngagementResults.OutsideHours;
            }
        }

        if (!await businessHoursGate.IsOpenAsync(activity.BusinessHoursCalendarId, now, contactTimeZoneId, cancellationToken))
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("Skipping SMS re-engagement for Activity {ActivityId}: outside business hours.", activity.ItemId.SanitizeLogValue());
            }

            return MessagingTelemetry.ReEngagementResults.OutsideHours;
        }

        var profileId = string.IsNullOrWhiteSpace(chatSession.ProfileId) ? activity.AIProfileId : chatSession.ProfileId;

        if (string.IsNullOrWhiteSpace(profileId))
        {
            return null;
        }

        var profile = await services.GetRequiredService<IAIProfileManager>().FindByIdAsync(profileId, cancellationToken);

        if (profile is null || profile.Type != AIProfileType.Chat)
        {
            return null;
        }

        // Serialize against the live reply path on the same per-conversation lock. If a reply is being sent we simply
        // skip this pass; the nudge is retried next run.
        var (locker, locked) = await services.GetRequiredService<ILocalLock>().TryAcquireLockAsync(
            $"SMS_CONVERSATION_{chatSession.SessionId}",
            TimeSpan.Zero,
            TimeSpan.FromMinutes(2));

        if (!locked)
        {
            return MessagingTelemetry.ReEngagementResults.Busy;
        }

        await using (locker)
        {
            // Read under the lock: a live reply may have just answered, the no-response timeout may have closed the
            // conversation, or another node may have nudged, which changes the step to send.
            var currentActivity = await services.GetRequiredService<IOmnichannelActivityStore>().FindByIdAsync(activity.ItemId, cancellationToken);

            if (currentActivity is null ||
                currentActivity.Status != ActivityStatus.AwaitingCustomerAnswer ||
                currentActivity.ReEngagementAttempts != activity.ReEngagementAttempts)
            {
                return null;
            }

            var latestPrompts = (await promptStore.GetPromptsAsync(chatSession.SessionId))
                .Where(x => !x.IsGeneratedPrompt)
                .ToList();

            if (latestPrompts.LastOrDefault()?.Role != ChatRole.Assistant)
            {
                // The customer replied in the meantime; nothing to nudge.
                return null;
            }

            string message;

            if (step.IsAiGenerated)
            {
                // The AI composes the nudge from the conversation, guided by the step's optional instruction.
                var transcript = latestPrompts
                    .Select(prompt => new ChatMessage(prompt.Role, prompt.Content))
                    .ToList();

                var context = await services.GetRequiredService<IAICompletionContextBuilder>().BuildAsync(profile, ctx =>
                {
                    ctx.SystemMessage = BuildReEngagementSystemMessage(step.Message);
                    ctx.DisableTools = true;
                }, cancellationToken);
                context.AdditionalProperties["Session"] = chatSession;

                var deployment = await services.GetRequiredService<IAIDeploymentManager>().ResolveSlotAsync(AIDeploymentSlotNames.Chat, deploymentName: context.ChatDeploymentName, cancellationToken: cancellationToken);

                if (deployment is null)
                {
                    return MessagingTelemetry.ReEngagementResults.NoContent;
                }

                using var usageScope = AIUsageScope.Begin(contextType: AIUsageCategories.Sms, purpose: AIUsageFeaturePurposes.ReEngagement);
                var completion = await services.GetRequiredService<IAICompletionService>().CompleteAsync(deployment, transcript, context, cancellationToken);
                message = completion?.Messages?.FirstOrDefault()?.Text?.Trim();
            }
            else
            {
                // A defined-message step sends its verbiage exactly as written.
                message = step.Message?.Trim();
            }

            if (string.IsNullOrWhiteSpace(message))
            {
                logger.LogWarning("The re-engagement step produced no content for Activity {ActivityId}; skipping.", activity.ItemId.SanitizeLogValue());

                return MessagingTelemetry.ReEngagementResults.NoContent;
            }

            // Composing takes a while, and the no-response timeout doesn't take this lock: it may have closed the conversation.
            if (!await IsStillWaitingAsync(services, activity.ItemId, cancellationToken))
            {
                return null;
            }

            // The nudge leaves through the provider that owns the endpoint's number, as the conversation's replies do.
            var result = await SmsAutomatedSend.SendAsync(services.GetRequiredService<ISmsProviderRouter>(), new SmsMessage
            {
                To = currentActivity.PreferredDestination,
                From = endpoint.Value,
                Body = message,
            }, cancellationToken);

            if (!result.Succeeded)
            {
                logger.LogWarning("The SMS provider reported a failed re-engagement send for Activity {ActivityId}.", activity.ItemId.SanitizeLogValue());

                return MessagingTelemetry.ReEngagementResults.SendFailed;
            }

            await promptStore.CreateAsync(new AIChatSessionPrompt
            {
                ItemId = UniqueId.GenerateId(),
                SessionId = chatSession.SessionId,
                Role = ChatRole.Assistant,
                Content = message,
                CreatedUtc = now,
            }, CancellationToken.None);

            chatSession.LastActivityUtc = now;
            await chatSessionManager.SaveAsync(chatSession, CancellationToken.None);

            // The text went out, so the transcript records it now, before the activity write below and while the lock is
            // held: a conflict on the activity can then not undo it, and the next follow-up counts from this text.
            await services.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);

            await RecordAttemptAsync(services, activity.ItemId, now);

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Sent SMS re-engagement {Attempt}/{Max} for Activity {ActivityId}.", activity.ReEngagementAttempts + 1, cadence.Steps.Count, activity.ItemId.SanitizeLogValue());
            }

            return MessagingTelemetry.ReEngagementResults.Sent;
        }
    }

    // In a scope of its own, because the session of this one keeps the activity it read before.
    private static async Task<bool> IsStillWaitingAsync(IServiceProvider serviceProvider, string activityId, CancellationToken cancellationToken)
    {
        var waiting = false;

        await ScopedWork.RunAsync(serviceProvider, async services =>
        {
            var activity = await services.GetRequiredService<IOmnichannelActivityStore>().FindByIdAsync(activityId, cancellationToken);
            waiting = activity?.Status == ActivityStatus.AwaitingCustomerAnswer;
        });

        return waiting;
    }

    // Other jobs change the same activity at the same time, such as the no-response timeout. The attempt is added to
    // whatever they saved, so neither change is lost.
    private static Task RecordAttemptAsync(IServiceProvider serviceProvider, string activityId, DateTime sentUtc)
        => ScopedWork.RunUntilSavedAsync(serviceProvider, async services =>
        {
            var activityStore = services.GetRequiredService<IOmnichannelActivityStore>();
            var activity = await activityStore.FindByIdAsync(activityId, CancellationToken.None);

            if (activity is null)
            {
                return;
            }

            activity.ReEngagementAttempts++;
            activity.LastReEngagementUtc = sentUtc;

            if (activity.Status == ActivityStatus.AwaitingCustomerAnswer)
            {
                // Restart the no-response window so the contact gets the full timeout to answer the nudge before the
                // conversation is failed.
                var flowSettings = await services.GetRequiredService<ISubjectFlowSettingsService>().FindConfiguredFlowSettingsAsync(activity.SubjectContentType, CancellationToken.None);

                if (flowSettings is not null && OmnichannelAutomationHelper.HasNoResponseTimeout(flowSettings))
                {
                    activity.ScheduledUtc = OmnichannelAutomationHelper.ResolveNoResponseDeadline(flowSettings, sentUtc);
                }
            }

            await activityStore.UpdateAsync(activity, CancellationToken.None);
        });
}
