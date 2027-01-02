using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Chat.Services;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Webhooks;
using CrestApps.OrchardCore.AI.Workflows.Models;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// job that periodically closes inactive AI chat sessions, retries
/// pending post-close processing, and triggers workflow events.
/// Uses <see cref="IAIChatSessionStore"/> for unscoped data access (no HTTP context dependency),
/// and <see cref="AIChatSessionPostCloseProcessor"/> from the framework for post-close logic.
/// </summary>
public sealed class AIChatSessionCloseJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AIChatSessionClose";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => AIConversationJobLocks.Expiration;

    /// <inheritdoc/>
    protected override string LockName => AIConversationJobLocks.Conversations;

    /// <inheritdoc/>
    protected override bool TakesTurns => true;

    private static readonly TimeSpan _defaultInactivityTimeout = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan _retryDelay = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AIChatSessionCloseJob>("AI chat session close");
        job.Description = LocalizationSource.Create<AIChatSessionCloseJob>("Periodically closes inactive AI chat sessions, retries pending post-close processing, and triggers workflow events.");
        job.Schedule = "*/10 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => DoWorkCoreAsync(run, serviceProvider, cancellationToken);

    private static async Task DoWorkCoreAsync(MeasuredTaskRun run, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var clock = serviceProvider.GetRequiredService<IClock>();
        var sessionStore = serviceProvider.GetRequiredService<IAIChatSessionStore>();
        var profileManager = serviceProvider.GetRequiredService<IAIProfileManager>();
        var promptStore = serviceProvider.GetRequiredService<IAIChatSessionPromptStore>();
        var postCloseProcessor = serviceProvider.GetRequiredService<AIChatSessionPostCloseProcessor>();
        var storeCommitter = serviceProvider.GetRequiredService<IStoreCommitter>();
        var closer = serviceProvider.GetRequiredService<AIChatSessionCloser>();
        var logger = serviceProvider.GetRequiredService<ILogger<AIChatSessionCloseJob>>();

        var utcNow = clock.UtcNow;

        // A model processes each conversation. The run stops, and saves, before other jobs could take the lock.
        var deadline = utcNow + (AIConversationJobLocks.Expiration * 0.6);
        var profiles = await profileManager.GetAsync(AIProfileType.Chat, cancellationToken);

        foreach (var profile in profiles)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (clock.UtcNow > deadline)
            {
                run.BudgetExceeded();

                break;
            }

            await CloseInactiveSessionsAsync(run, clock, deadline, closer, sessionStore, promptStore, profile, utcNow, logger, cancellationToken);
            await RetryPendingProcessingAsync(run, clock, deadline, serviceProvider, sessionStore, promptStore, postCloseProcessor, profile, utcNow, logger, cancellationToken);
        }

        await storeCommitter.CommitAsync(cancellationToken);

        if (run.Items.Count == 0)
        {
            // No session was inactive and no post-close processing was due.
            run.Skip();
        }
    }

    private static async Task CloseInactiveSessionsAsync(
        MeasuredTaskRun run,
        IClock clock,
        DateTime deadline,
        AIChatSessionCloser closer,
        IAIChatSessionStore sessionStore,
        IAIChatSessionPromptStore promptStore,
        AIProfile profile,
        DateTime utcNow,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var cutoffUtc = utcNow - GetInactivityTimeout(profile);
        var inactiveSessions = await sessionStore.GetInactiveActiveSessionsAsync(profile.ItemId, cutoffUtc, cancellationToken);

        foreach (var chatSession in inactiveSessions)
        {
            if (cancellationToken.IsCancellationRequested || clock.UtcNow > deadline)
            {
                break;
            }

            var prompts = await promptStore.GetPromptsAsync(chatSession.SessionId);
            await closer.CloseAsync(profile, chatSession, prompts, cancellationToken);
            run.AddItems(1, "closed");

            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug(
                    "Finalized inactive session '{SessionId}' for profile '{ProfileId}' as '{Status}'.",
                    chatSession.SessionId,
                    profile.ItemId,
                    chatSession.Status);
            }
        }
    }

    private static async Task RetryPendingProcessingAsync(
        MeasuredTaskRun run,
        IClock clock,
        DateTime deadline,
        IServiceProvider serviceProvider,
        IAIChatSessionStore sessionStore,
        IAIChatSessionPromptStore promptStore,
        AIChatSessionPostCloseProcessor postCloseProcessor,
        AIProfile profile,
        DateTime utcNow,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var closedSessions = await sessionStore.GetClosedSessionsAsync(profile.ItemId, cancellationToken);

        var pendingSessions = closedSessions
            .Where(s => postCloseProcessor.NeedsProcessing(profile, s))
            .ToArray();

        foreach (var chatSession in pendingSessions)
        {
            if (cancellationToken.IsCancellationRequested || clock.UtcNow > deadline)
            {
                break;
            }

            if (chatSession.PostSessionProcessingAttempts >= postCloseProcessor.MaxPostCloseAttempts)
            {
                chatSession.PostSessionProcessingStatus = PostSessionProcessingStatus.Failed;
                await sessionStore.SaveAsync(chatSession, cancellationToken);
                run.AddItems(1, "post_processing_gave_up");

                logger.LogWarning(
                    "Post-close processing for session '{SessionId}' exceeded the maximum number of attempts ({MaxAttempts}).",
                    chatSession.SessionId,
                    postCloseProcessor.MaxPostCloseAttempts);

                continue;
            }

            if (chatSession.PostSessionProcessingLastAttemptUtc.HasValue
                && utcNow - chatSession.PostSessionProcessingLastAttemptUtc.Value < _retryDelay)
            {
                continue;
            }

            var prompts = await promptStore.GetPromptsAsync(chatSession.SessionId);

            using (AIAgentUsageScope.Begin(profile))
            {
                await postCloseProcessor.ProcessAsync(profile, chatSession, prompts, cancellationToken);
            }

            await sessionStore.SaveAsync(chatSession, cancellationToken);
            run.AddItems(1, "post_processing_retried");

            if (chatSession.PostSessionProcessingStatus == PostSessionProcessingStatus.Completed)
            {
                await TriggerPostProcessedWorkflowAsync(run, serviceProvider, profile, chatSession, logger);
            }
        }
    }

    private static TimeSpan GetInactivityTimeout(AIProfile profile)
    {
        var settings = profile.GetOrCreateSettings<AIProfileDataExtractionSettings>();

        return settings?.SessionInactivityTimeoutInMinutes > 0
            ? TimeSpan.FromMinutes(settings.SessionInactivityTimeoutInMinutes)
            : _defaultInactivityTimeout;
    }

    private static async Task TriggerPostProcessedWorkflowAsync(
        MeasuredTaskRun run,
        IServiceProvider serviceProvider,
        AIProfile profile,
        AIChatSession chatSession,
        ILogger logger)
    {
        await AIWebhookPublisher.TryPublishAsync(serviceProvider, AIWebhookEvents.ConversationAnalyzed, AIWebhookPayloads.Analyzed(chatSession, profile));

        var workflowManager = serviceProvider.GetService<IWorkflowManager>();

        if (workflowManager is null)
        {
            return;
        }

        try
        {
            var input = new Dictionary<string, object>
            {
                { "SessionId", chatSession.SessionId },
                { "ProfileId", profile.ItemId },
                { "Session", chatSession },
                { "Profile", profile },
                { "Results", chatSession.PostSessionResults },
            };

            await AIChatSessionCloser.AddTranscriptAsync(serviceProvider, input, chatSession);

            await workflowManager.TriggerEventAsync(
                nameof(AIChatSessionPostProcessedEvent),
                input,
                correlationId: chatSession.SessionId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to trigger AIChatSessionPostProcessedEvent for session '{SessionId}'.", chatSession.SessionId);
            run.ReportError(ex);
        }
    }
}
