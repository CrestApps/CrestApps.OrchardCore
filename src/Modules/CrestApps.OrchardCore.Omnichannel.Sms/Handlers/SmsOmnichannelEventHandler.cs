using CrestApps.Core.AI.Guardrails;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Handlers;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Resilience;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Telemetry;
using CrestApps.OrchardCore.Omnichannel.Sms.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Entities;
using OrchardCore.Flows.Models;
using OrchardCore.Locking;
using OrchardCore.Json;
using OrchardCore.Modules;
using OrchardCore.Sms;
using YesSql;

namespace CrestApps.OrchardCore.Omnichannel.Sms.Handlers;

internal sealed class SmsOmnichannelEventHandler : IOmnichannelEventHandler
{
    private const string SmsConclusionAnalysisPromptId = "sms-conclusion-analysis";

    // The shared AI profile prompt appends this control marker when it decides the conversation is over (the voice
    // channel uses it to hang up). It must be stripped from the customer-facing SMS, and it doubles as a reliable
    // signal to conclude the activity.
    private const string HangupMarker = "[[HANGUP]]";

    // Before each reply the agent judges whether a reply is actually warranted, the way a person would glance at the
    // thread and sometimes send nothing. This keeps the AI from parroting a message that repeats what was already
    // covered, acknowledging a bare "ok"/"thanks", or reviving a conversation that has naturally wound down.
    private const string ShouldRespondPrompt =
        """
        You are the sales agent in an ongoing SMS conversation with a customer. Read the whole conversation, then
        decide whether the agent should send a NEW reply to the customer's most recent message right now.
        Set ShouldRespond to true whenever the customer answered a question you asked or gave new information —
        including a short confirmation such as "yes" or "no" in response to your question — because a person would
        acknowledge it and then either continue or gracefully close the conversation.
        Set ShouldRespond to false only when a thoughtful human agent would genuinely send nothing: the latest message
        is a bare acknowledgement that needs no follow-up (such as "ok" or "thanks") after you have already wrapped up;
        or it merely repeats a point you already asked about or answered and adds no new information; or the
        conversation has clearly ended. When you are unsure, prefer to respond. Always include a short Reason.
        """;

    private readonly IAIChatSessionManager _chatSessionManager;
    private readonly IAIChatSessionPromptStore _promptStore;
    private readonly IAICompletionService _aICompletionService;
    private readonly IOmnichannelHandoffTurn _handoffTurn;
    private readonly IAutomatedConversationGate _conversationGate;
    private readonly IAIClientFactory _aiClientFactory;
    private readonly IAIDeploymentManager _deploymentManager;
    private readonly IAICompletionContextBuilder _completionContextBuilder;
    private readonly IAIProfileManager _profileManager;
    private readonly ITemplateService _aiTemplateService;
    private readonly IOmnichannelChannelEndpointManager _channelEndpointsManager;
    private readonly ISubjectFlowSettingsService _subjectFlowSettingsService;
    private readonly IContentManager _contentManager;
    private readonly IClock _clock;
    private readonly ISession _session;

    private readonly ISmsProviderRouter _smsProviderRouter;

    private readonly IOmnichannelActivityStore _omnichannelActivityStore;
    private readonly IEnumerable<IOmnichannelHandoffService> _handoffServices;
    private readonly ILocalLock _localLock;
    private readonly IToolRegistry _toolRegistry;
    private readonly IAIToolAccessGate _accessGate;
    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IOmnichannelConversationContextFactory _conversationContextFactory;
    private readonly IAIConversationTurnNotifier _turnNotifier;
    private readonly IUserAccessor _userAccessor;
    private readonly AIGuardrailService _guardrails;
    private readonly IEnumerable<IMessagingAIConversationStarter> _aiConversationStarters;
    private readonly DocumentJsonSerializerOptions _jsonSerializerOptions;
    private readonly Redactor _addressRedactor;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SmsOmnichannelEventHandler"/> class.
    /// </summary>
    /// <param name="chatSessionManager">The chat session manager.</param>
    /// <param name="promptStore">The prompt store.</param>
    /// <param name="aICompletionService">The AI completion service.</param>
    /// <param name="deploymentManager">The deployment manager.</param>
    /// <param name="completionContextBuilder">The AI completion context builder.</param>
    /// <param name="profileManager">The AI profile manager.</param>
    /// <param name="aiTemplateService">The ai template service.</param>
    /// <param name="channelEndpointsManager">The channel endpoints manager.</param>
    /// <param name="subjectFlowSettingsService">The subject flow settings service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="session">The session.</param>
    /// <param name="smsProviderRouter">The router that sends through the provider owning the sending number.</param>
    /// <param name="omnichannelActivityStore">The omnichannel activity store.</param>
    /// <param name="jsonSerializerOptions">The json serializer options.</param>
    /// <param name="aiConversationStarters">Start an AI conversation for a text to a number routed to an AI agent.</param>
    /// <param name="redactorProvider">The redactor provider used to redact sensitive values before logging.</param>
    /// <param name="toolRegistry">The tool registry, which supplies the profile's tools for each reply.</param>
    /// <param name="accessGate">Decides which of the profile's tools a texter, who is not signed in, is offered.</param>
    /// <param name="toolDefinitions">The registered tools, which hold the rule of the transfer tool.</param>
    /// <param name="conversationContextFactory">Describes the thread as a conversation for the system message, tools and workflows.</param>
    /// <param name="turnNotifier">Tells the conversation turn handlers about each saved turn.</param>
    /// <param name="userAccessor">Holds who the tools are called for.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SmsOmnichannelEventHandler(
        IAIChatSessionManager chatSessionManager,
        IAIChatSessionPromptStore promptStore,
        IAICompletionService aICompletionService,
        IOmnichannelHandoffTurn handoffTurn,
        IAutomatedConversationGate conversationGate,
        IAIClientFactory aiClientFactory,
        IAIDeploymentManager deploymentManager,
        IAICompletionContextBuilder completionContextBuilder,
        IAIProfileManager profileManager,
        ITemplateService aiTemplateService,
        IOmnichannelChannelEndpointManager channelEndpointsManager,
        ISubjectFlowSettingsService subjectFlowSettingsService,
        IContentManager contentManager,
        IClock clock,
        ISession session,
        ISmsProviderRouter smsProviderRouter,
        IOmnichannelActivityStore omnichannelActivityStore,
        IEnumerable<IOmnichannelHandoffService> handoffServices,
        ILocalLock localLock,
        IEnumerable<IMessagingAIConversationStarter> aiConversationStarters,
        IOptions<DocumentJsonSerializerOptions> jsonSerializerOptions,
        IRedactorProvider redactorProvider,
        IToolRegistry toolRegistry,
        IAIToolAccessGate accessGate,
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IOmnichannelConversationContextFactory conversationContextFactory,
        IAIConversationTurnNotifier turnNotifier,
        IUserAccessor userAccessor,
        AIGuardrailService guardrails,
        ILogger<SmsOmnichannelEventHandler> logger,
        IStringLocalizer<SmsOmnichannelEventHandler> stringLocalizer)
    {
        _chatSessionManager = chatSessionManager;
        _promptStore = promptStore;
        _aICompletionService = aICompletionService;
        _handoffTurn = handoffTurn;
        _conversationGate = conversationGate;
        _aiClientFactory = aiClientFactory;
        _deploymentManager = deploymentManager;
        _completionContextBuilder = completionContextBuilder;
        _profileManager = profileManager;
        _aiTemplateService = aiTemplateService;
        _channelEndpointsManager = channelEndpointsManager;
        _subjectFlowSettingsService = subjectFlowSettingsService;
        _contentManager = contentManager;
        _clock = clock;
        _session = session;
        _smsProviderRouter = smsProviderRouter;
        _omnichannelActivityStore = omnichannelActivityStore;
        _handoffServices = handoffServices;
        _localLock = localLock;
        _aiConversationStarters = aiConversationStarters;
        _toolRegistry = toolRegistry;
        _accessGate = accessGate;
        _toolDefinitions = toolDefinitions.Value;
        _guardrails = guardrails;
        _conversationContextFactory = conversationContextFactory;
        _turnNotifier = turnNotifier;
        _userAccessor = userAccessor;

        _jsonSerializerOptions = jsonSerializerOptions.Value;
        _addressRedactor = redactorProvider.GetRedactor(LogDataClassifications.AddressSet);
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Handles the async.
    /// </summary>
    /// <param name="omnichannelEvent">The omnichannel event.</param>
    public async Task HandleAsync(OmnichannelEvent omnichannelEvent, CancellationToken cancellationToken = default)
    {
        if (omnichannelEvent.EventType != OmnichannelConstants.Events.SmsReceived ||
            omnichannelEvent.Message.Channel != OmnichannelConstants.Channels.Sms ||
            !omnichannelEvent.Message.IsInbound)
        {
            return;
        }

        var serviceAddress = omnichannelEvent.Message.ServiceAddress.GetCleanedPhoneNumber();

        var endpoint = await _channelEndpointsManager.GetByServiceAddressAsync(omnichannelEvent.Message.Channel, serviceAddress, cancellationToken);

        if (endpoint is null)
        {
            _logger.LogWarning("No channel endpoint found for incoming SMS message. Channel: {Channel}, Service Address: {ServiceAddress}", omnichannelEvent.Message.Channel.SanitizeLogValue(), _addressRedactor.Redact(omnichannelEvent.Message.ServiceAddress));

            return;
        }

        var activity = await _omnichannelActivityStore.GetAsync(omnichannelEvent.Message.Channel,
        endpoint.GetKnownIds(),
        omnichannelEvent.Message.CustomerAddress,
        ActivityInteractionType.Automated,
        cancellationToken);

        // A number whose text entry point routes to an AI agent has the AI take the customer's first message. The
        // starter is shared with the messaging workspace, so whichever handles the text first starts the conversation,
        // and it is read back here as the starter committed it.
        if ((activity is null || activity.Status.IsTerminal()) &&
            await StartAIConversationAsync(omnichannelEvent.Message, endpoint, cancellationToken))
        {
            activity = await _omnichannelActivityStore.GetAsync(omnichannelEvent.Message.Channel,
                endpoint.GetKnownIds(),
                omnichannelEvent.Message.CustomerAddress,
                ActivityInteractionType.Automated,
                cancellationToken);
        }

        if (activity is null)
        {
            // No automated conversation on this number is the ordinary case for a person-to-person thread: the SMS
            // portal's inbound pipeline, another handler on this same event, records and routes it. Not a warning.
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug("No automated Activity is linked to the incoming SMS message, so the automated agent leaves it to the other handlers. Channel: {Channel}, Service Address: {ServiceAddress}, Customer Address: {CustomerAddress}", omnichannelEvent.Message.Channel.SanitizeLogValue(), _addressRedactor.Redact(omnichannelEvent.Message.ServiceAddress), _addressRedactor.Redact(omnichannelEvent.Message.CustomerAddress));
            }

            return;
        }

        // The conversation has a natural end. Once an automated activity has concluded (Completed), been cancelled
        // (opt-out), failed (no-response timeout / exhausted attempts), or purged, it must not be reopened: a later
        // "thanks" or "ok" from the customer is acknowledged as history but does not resurrect the AI and start
        // replying again. GetAsync returns the latest activity for this number regardless of status, so this guard is
        // what stops a closed conversation from answering on and on after it has already ended.
        if (activity.Status is ActivityStatus.Completed
            or ActivityStatus.Cancelled
            or ActivityStatus.Failed
            or ActivityStatus.Purged)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug("Ignoring an inbound SMS for Activity {ActivityId} because the automated conversation has already ended with status {Status}.", activity.ItemId.SanitizeLogValue(), activity.Status);
            }

            return;
        }

        var flowSettings = await FindFlowSettingsAsync(activity.SubjectContentType, cancellationToken);

        if (OmnichannelSmsComplianceHelper.IsOptOutRequest(omnichannelEvent.Message.Content, flowSettings?.SmsOptOutKeywords))
        {
            await ApplySmsOptOutAsync(activity, cancellationToken);

            return;
        }

        if (flowSettings is null)
        {
            if (!string.IsNullOrWhiteSpace(activity.SubjectContentType))
            {
                _logger.LogWarning("The subject flow settings for subject '{SubjectContentType}' associated with Activity {ActivityId} were not found. Cannot process incoming SMS message.", activity.SubjectContentType, activity.ItemId.SanitizeLogValue());

                return;
            }

            // An entry point's AI agent answering a number with no inbound SMS subject: the AI converses on its profile
            // alone, with no dispositions to choose from and no hand-off.
            flowSettings = new SubjectFlowSettings();
        }

        var profileId = string.IsNullOrWhiteSpace(activity.AIProfileId)
            ? flowSettings.ProfileId
            : activity.AIProfileId;

        if (string.IsNullOrWhiteSpace(profileId))
        {
            _logger.LogWarning("The subject flow settings for subject '{SubjectContentType}' associated with Activity {ActivityId} do not have an AI profile. Cannot process incoming SMS message.", activity.SubjectContentType, activity.ItemId.SanitizeLogValue());

            return;
        }

        var profile = await _profileManager.FindByIdAsync(profileId, cancellationToken);

        if (profile is null || profile.Type != AIProfileType.Chat)
        {
            _logger.LogWarning("The AI profile '{ProfileId}' associated with Activity {ActivityId} was not found or is not a chat profile. Cannot process incoming SMS message.", profileId.SanitizeLogValue(), activity.ItemId.SanitizeLogValue());

            return;
        }

        if (string.IsNullOrWhiteSpace(activity.AISessionId))
        {
            _logger.LogWarning("The linked Activity {ActivityId} does not have an AI Session associated with it. Cannot process incoming SMS message.", activity.ItemId.SanitizeLogValue());

            return;
        }

        var chatSession = await _chatSessionManager.FindByIdAsync(activity.AISessionId, cancellationToken);

        if (chatSession is null)
        {
            _logger.LogWarning("The AI Chat Session {AISessionId} associated with Activity {ActivityId} was not found. Cannot process incoming SMS message.", activity.AISessionId.SanitizeLogValue(), activity.ItemId.SanitizeLogValue());

            return;
        }

        if (!string.IsNullOrWhiteSpace(chatSession.ProfileId) &&
            !string.Equals(chatSession.ProfileId, profile.ItemId, StringComparison.OrdinalIgnoreCase))
        {
            profile = await _profileManager.FindByIdAsync(chatSession.ProfileId, cancellationToken);

            if (profile is null || profile.Type != AIProfileType.Chat)
            {
                _logger.LogWarning("The AI profile '{ProfileId}' associated with AI Chat Session {AISessionId} was not found or is not a chat profile. Cannot process incoming SMS message.", chatSession.ProfileId.SanitizeLogValue(), chatSession.SessionId.SanitizeLogValue());

                return;
            }
        }

        // Tag every log line for this turn with the conversation's identifiers so a single customer's exchange can be
        // followed end to end when many conversations are interleaved in the log (this also enriches the webhook's
        // MessageSid scope, and adds the correlation for the recovery path, which does not go through the webhook).
        using var conversationLogScope = _logger.BeginScope(new Dictionary<string, object>
        {
            ["ActivityId"] = activity.ItemId,
            ["SessionId"] = chatSession.SessionId,
            ["Channel"] = OmnichannelConstants.Channels.Sms,
            ["Direction"] = "inbound",

            // The automated conversation lives in its AI chat session, so the session is the conversation's id here;
            // the human thread a handoff opens is logged under its own id.
            ["ConversationId"] = chatSession.SessionId,
        });

        // One span and one result per customer turn. Ids go on the span only; the metrics carry the channel and the result.
        using var turn = MessagingTelemetry.StartAITurn(OmnichannelConstants.Channels.Sms);
        turn.SetSpanTag(MessagingTelemetry.ActivityIdSpanTag, activity.ItemId);
        turn.SetSpanTag(MessagingTelemetry.AISessionIdSpanTag, chatSession.SessionId);

        // Store the inbound customer message, unless it is already the trailing message in the transcript. This makes
        // the handler idempotent so it can be re-driven safely: a Twilio re-delivery of the same message, or the
        // owed-reply recovery task re-driving a conversation whose in-memory generation was lost on a restart, must
        // not append a duplicate customer turn that the model would then read twice.
        var existingPrompts = (await _promptStore.GetPromptsAsync(chatSession.SessionId))
            .Where(x => !x.IsGeneratedPrompt)
            .ToList();

        var lastPrompt = existingPrompts.LastOrDefault();
        var alreadyStored = lastPrompt is not null
            && lastPrompt.Role == ChatRole.User
            && string.Equals(lastPrompt.Content?.Trim(), omnichannelEvent.Message.Content?.Trim(), StringComparison.Ordinal);

        if (!alreadyStored)
        {
            // The prompt remembers the provider's message id, so the handoff can tell the human thread which text
            // this was and the thread never records the same message twice.
            await _promptStore.CreateAsync(SmsHandoffTranscript.CreateCustomerPrompt(chatSession.SessionId, omnichannelEvent.Message, _clock.UtcNow), cancellationToken);
            await _turnNotifier.NotifyAsync(chatSession, AIConversationTurn.CustomerRole, omnichannelEvent.Message?.Content, cancellationToken);
        }

        // One AI response per conversation at a time. Register this turn as the active generation, cancelling any
        // response that is still being composed for this conversation — the customer's new message makes it stale.
        // A later message will cancel us in turn. `generationToken` threads that cancellation through the settle,
        // the should-respond check, the AI call and the "typing" pause, so a superseded turn stops promptly and only
        // the newest turn goes on to send. The lock below still serializes the send itself so two responses can never
        // be dispatched at once. (ILocalLock is a real in-process lock; IDistributedLock is a no-op here — no Redis.)
        using var generation = _conversationGate.Begin(chatSession.SessionId, cancellationToken);
        var generationToken = generation.Token;

        var hangupRequested = false;

        // A turn is "handled" once we replied or the agent deliberately chose not to; both advance the activity and
        // run the conclusion check, so a skipped reply never strands a naturally-ended thread.
        var handledTurn = false;

        // Resolve the SMS handoff destination once for this turn. Handoff is only offered to the model, and only
        // honored, when the flow both enables it (with a target queue) and a channel implementation is registered
        // (the SMS Portal feature). This prevents the model from promising a human when there is nowhere to route.
        var smsHandoffService = _handoffServices?.FirstOrDefault(service => service.CanHandle(OmnichannelConstants.Channels.Sms));
        var handoffAvailable = smsHandoffService is not null && OmnichannelHandoffHelper.IsHandoffEnabled(flowSettings);
        var handoffRequested = false;
        string handoffReason = null;

        try
        {
            var (locker, locked) = await _localLock.TryAcquireLockAsync(
                $"SMS_CONVERSATION_{chatSession.SessionId}",
                TimeSpan.FromSeconds(90),
                TimeSpan.FromMinutes(2));

            if (!locked)
            {
                _logger.LogWarning("Timed out waiting for the SMS conversation lock for Activity {ActivityId}.", activity.ItemId.SanitizeLogValue());
                turn.Complete(MessagingTelemetry.AITurnResults.LockTimeout, CrestAppsOrchardCoreTelemetry.OutcomeTimeout);

                return;
            }

            await using (locker)
            {
                // The reply-pacing delay chosen when the inventory was loaded is snapshotted on the activity; fall back to
                // the subject flow's SMS delay only when the load did not configure one. It is the floor for the humanized
                // settle window below.
                var configuredDelay = OmnichannelAutomationHelper.ResolveResponseDelay(
                    activity.ResponseDelayMode,
                    activity.ResponseDelaySeconds,
                    activity.ResponseDelayJitterSeconds);

                if (configuredDelay is null && flowSettings.SmsResponseDelayInSeconds is > 0)
                {
                    configuredDelay = TimeSpan.FromSeconds(flowSettings.SmsResponseDelayInSeconds.Value);
                }

                while (true)
                {
                    // Only the customer messages received since our last reply are owed an answer. If a prior lock owner
                    // (or an earlier pass of this loop) already answered everything, nothing is pending and we stop
                    // without sending — this is what prevents replying again after the conversation naturally wound down,
                    // and what keeps concurrent handlers from producing a second, duplicate reply.
                    var conversation = (await _promptStore.GetPromptsAsync(chatSession.SessionId))
                        .Where(x => !x.IsGeneratedPrompt)
                        .ToList();

                    var pendingInbound = GetTrailingUserMessages(conversation);

                    if (pendingInbound.Count == 0)
                    {
                        turn.Complete(MessagingTelemetry.AITurnResults.NotOwed, CrestAppsOrchardCoreTelemetry.OutcomeSkipped);

                        break;
                    }

                    if (_logger.IsEnabled(LogLevel.Information))
                    {
                        _logger.LogInformation("Composing an automated SMS reply; {PendingCount} customer message(s) owed a response.", pendingInbound.Count);
                    }

                    // Humanized settle: a person reads the incoming text and thinks before replying, so wait at least a
                    // few seconds (never instant), longer the more the customer wrote, and answer several quick texts
                    // together. The AI call itself adds more time when it has to research, which reads as natural.
                    var readingDelay = OmnichannelAutomationHelper.ResolveHumanizedReadingDelay(
                        configuredDelay,
                        pendingInbound.Sum(p => p.Content?.Length ?? 0));

                    if (readingDelay > TimeSpan.Zero)
                    {
                        await Task.Delay(readingDelay, generationToken);
                    }

                    // Re-read after settling so any texts that landed during the wait are part of this single reply.
                    var promptsForReply = (await _promptStore.GetPromptsAsync(chatSession.SessionId))
                        .Where(x => !x.IsGeneratedPrompt)
                        .ToList();

                    // The messages this reply answers: every text since the last reply. An earlier attempt at the reply may
                    // have left the tools it ran on one of them, also an attempt that a newer text stopped before it was sent.
                    var owedPrompts = GetTrailingUserMessages(promptsForReply);
                    var answeredPrompt = owedPrompts.LastOrDefault();

                    var transcript = promptsForReply
                        .Select(prompt => new ChatMessage(prompt.Role, prompt.Content))
                        .ToList();

                    // Let the agent decide whether a reply is warranted at all. When it judges that a human would send
                    // nothing (a bare acknowledgement, a repeat of what was already covered, or a wound-down thread), stop
                    // this turn without replying instead of parroting another message.
                    if (!await ShouldRespondAsync(profile, transcript, activity, generationToken))
                    {
                        // The agent chose not to reply this turn. The turn is still handled: below we advance the activity
                        // and run the conclusion check, which closes the conversation if it has naturally ended.
                        if (_logger.IsEnabled(LogLevel.Information))
                        {
                            _logger.LogInformation("The agent chose not to reply to the current SMS turn; advancing without sending.");
                        }

                        handledTurn = true;
                        turn.Complete(MessagingTelemetry.AITurnResults.NoReply, CrestAppsOrchardCoreTelemetry.OutcomeSkipped);

                        break;
                    }

                    string bestChoice;

                    // Texts the profile's guardrails refuse are answered with its placeholder reply, without asking
                    // the model, so a refused request never reaches the tools either.
                    var refusedText = AIGuardrailService.IsOn(profile, AIGuardrailDirection.Customer)
                        ? await _guardrails.CheckAsync(profile, string.Join(Environment.NewLine, pendingInbound.Select(prompt => prompt.Content)), AIGuardrailDirection.Customer, chatSession.SessionId, generationToken)
                        : null;

                    if (refusedText is not null)
                    {
                        bestChoice = refusedText.Reply;
                    }
                    else
                    {
                        try
                        {
                            // The conversation this reply belongs to, current while the request is built (the system
                            // message is rendered with its values) and while the profile's tools run.
                            var conversationContext = await _conversationContextFactory.CreateAsync(activity, chatSession, profile, generationToken);
                            using var conversationScope = AIConversationScope.Begin(conversationContext);

                            // The tools run for the customer who texts, whatever started this reply.
                            using var visitorScope = _userAccessor.BeginVisitorScope();

                            using var invocationScope = AIInvocationScope.Begin();
                            invocationScope.Context.ToolExecutionContext = new AIToolExecutionContext(profile);
                            invocationScope.Context.ChatSession = chatSession;

                            var context = await _completionContextBuilder.BuildAsync(profile, cancellationToken: generationToken);
                            context.AdditionalProperties["Session"] = chatSession;
                            invocationScope.Context.CompletionContext = context;

                            // The profile's tools a texter may call, plus the transfer tool when a live agent is
                            // available. Anyone can text the number, so only tools marked safe for callers who are not
                            // signed in, or whose permission the Anonymous role holds, are offered. The completion
                            // service is called directly rather than through the orchestrator, so they must be attached
                            // here or the model sees no tools at all.
                            await AIConversationTools.AttachForVisitorAsync(
                                _toolRegistry,
                                _accessGate,
                                context,
                                handoffAvailable
                                    ? [AIConversationTools.SystemTool(_toolDefinitions, OmnichannelHandoffHelper.TransferToAgentToolName, "Transfers the current conversation to a live human agent.")]
                                    : [],
                                generationToken);

                            // What the tools did is kept with the customer's message, because a reply that is never sent is
                            // asked for again from a transcript that does not show it. The tools that already ran for this
                            // message return what they returned then, so asking again never books a callback twice. A tool
                            // that only reads still runs when it is asked something else, such as another order. The
                            // transfer tool only records a decision for this turn, so it always runs.
                            var toolRuns = new ConcurrentQueue<AIToolRun>();

                            AIConversationTools.RecordRuns(context, run =>
                            {
                                if (run.Name != OmnichannelHandoffHelper.TransferToAgentToolName)
                                {
                                    toolRuns.Enqueue(run);
                                }
                            });
                            AIConversationTools.Replay(context, owedPrompts.SelectMany(SmsToolRuns.GetRuns));

                            // When a live agent is available, guide the model on when to escalate. Guidance is injected
                            // as a leading system message so it never leaks into the separate should-respond evaluation
                            // above, which runs on the un-augmented transcript.
                            if (handoffAvailable)
                            {
                                var handoffInstructions = OmnichannelHandoffHelper.BuildHandoffInstructions(flowSettings);

                                if (!string.IsNullOrEmpty(handoffInstructions))
                                {
                                    transcript.Insert(0, new ChatMessage(ChatRole.System, handoffInstructions));
                                }
                            }

                            var deployment = await _deploymentManager.ResolveSlotAsync(AIDeploymentSlotNames.Chat, deploymentName: context.ChatDeploymentName, cancellationToken: generationToken)
                                ?? throw new InvalidOperationException($"Unable to resolve a chat deployment for AI profile '{profile.ItemId}'.");

                            // One AI request per turn, cancelled by generationToken the moment a newer inbound message arrives.
                            // A cancelled request unwinds the whole turn so the newer message regenerates the single reply
                            // against the full history, rather than this stale request answering a superseded transcript.
                            // The completion auto-invokes the transfer tool when the model decides to escalate; the tool
                            // records the decision on the scoped turn, which we reset first and read back afterwards.
                            _handoffTurn.Reset();

                            using var usageScope = AIUsageScope.Begin(contextType: AIUsageCategories.Sms);
                            ChatResponse completion;

                            try
                            {
                                completion = await _aICompletionService.CompleteAsync(deployment, transcript, context, generationToken);
                            }
                            finally
                            {
                                // Also when the provider failed after a tool ran: that reply is asked for again too. When this
                                // cannot be written the turn ends as a failed completion, because the reply could not be
                                // recorded either and would be sent twice.
                                await RecordToolRunsAsync(answeredPrompt, toolRuns, cancellationToken);
                            }

                            bestChoice = completion.GetAnswerText();
                            handoffRequested = handoffAvailable && _handoffTurn.HandoffRequested;

                            if (handoffRequested)
                            {
                                handoffReason = _handoffTurn.Reason;
                            }
                        }
                        catch (Exception ex) when (generationToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                        {
                            // A newer inbound message superseded this turn mid-generation. The cancellation can surface
                            // wrapped — the AI client turns the aborted HTTP call into its own exception type rather than an
                            // OperationCanceledException — so key off the token, not the exception type. Unwind as a
                            // supersede (not a failure) so the newer turn composes the one consolidated reply and this turn
                            // does not log a spurious error or strand the conversation.
                            throw new OperationCanceledException("The SMS reply generation was superseded by a newer inbound message.", ex, generationToken);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "AI Completion failed for Activity {ActivityId} using AI profile {ProfileId}.", activity.ItemId.SanitizeLogValue(), profile.ItemId.SanitizeLogValue());
                            turn.Complete(MessagingTelemetry.AITurnResults.CompletionFailed, CrestAppsOrchardCoreTelemetry.OutcomeError);

                            break;
                        }
                    }

                    // A model that asked for the handoff and then said nothing still hands over: the bridge line below is
                    // sent for it.
                    if (string.IsNullOrWhiteSpace(bestChoice) && !handoffRequested)
                    {
                        _logger.LogWarning("AI Completion did not return any content for Activity {ActivityId} using AI profile {ProfileId}.", activity.ItemId.SanitizeLogValue(), profile.ItemId.SanitizeLogValue());
                        turn.Complete(MessagingTelemetry.AITurnResults.EmptyReply, CrestAppsOrchardCoreTelemetry.OutcomeError);

                        break;
                    }

                    // The model signals the end of the conversation with the hangup marker. Strip it so the customer never
                    // sees the control token, and remember that a conclusion was requested so the deferred analysis
                    // concludes the activity even if its own detection is unsure.
                    if (bestChoice.Contains(HangupMarker, StringComparison.Ordinal))
                    {
                        hangupRequested = true;
                        bestChoice = bestChoice.Replace(HangupMarker, string.Empty, StringComparison.Ordinal).Trim();
                    }

                    // A reply the guardrails refuse is replaced before it is sent. What the model decided to do (hand
                    // over, wrap up) stands; only its words change.
                    if (refusedText is null && !string.IsNullOrWhiteSpace(bestChoice) && AIGuardrailService.IsOn(profile, AIGuardrailDirection.Reply))
                    {
                        var refusedReply = await _guardrails.CheckAsync(profile, bestChoice, AIGuardrailDirection.Reply, chatSession.SessionId, generationToken);

                        if (refusedReply is not null)
                        {
                            bestChoice = refusedReply.Reply;
                        }
                    }

                    // handoffRequested was set from the transfer tool the model invoked during the completion above.
                    if (string.IsNullOrWhiteSpace(bestChoice))
                    {
                        // The model ended with no words, or with only a marker. Send the neutral bridge line for a handoff,
                        // or a neutral sign-off otherwise.
                        bestChoice = handoffRequested
                            ? S["Thanks! I'm connecting you with a specialist who will continue from here."].Value
                            : S["Thanks for your time. Goodbye."].Value;
                    }

                    // Humanized typing: a longer reply appears to take longer to type, so pause proportionally before it
                    // is sent (bounded so the turn stays well under the conversation lock lease).
                    var typingDelay = OmnichannelAutomationHelper.ResolveHumanizedTypingDelay(bestChoice.Length);

                    if (typingDelay > TimeSpan.Zero)
                    {
                        await Task.Delay(typingDelay, generationToken);
                    }

                    // Final guard before sending: if any newer inbound message arrived while we settled, composed, or
                    // "typed", it has cancelled this turn. Do NOT send this now-stale reply — throw so the outer handler
                    // stops and the newer turn sends the one consolidated reply that accounts for the whole history.
                    generationToken.ThrowIfCancellationRequested();

                    bool sendSucceeded;

                    try
                    {
                        // The reply leaves through the provider that owns the endpoint's number, which is the one
                        // the customer texted; the tenant default may be a different carrier.
                        var result = await SmsAutomatedSend.SendAsync(_smsProviderRouter, new SmsMessage
                        {
                            To = activity.PreferredDestination,
                            From = endpoint.Value,
                            Body = bestChoice,
                        }, cancellationToken);

                        sendSucceeded = result.Succeeded;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send SMS message to {To} for Activity {ActivityId}.", _addressRedactor.Redact(activity.PreferredDestination), activity.ItemId.SanitizeLogValue());
                        turn.Complete(MessagingTelemetry.AITurnResults.SendFailed, CrestAppsOrchardCoreTelemetry.OutcomeError);

                        break;
                    }

                    if (!sendSucceeded)
                    {
                        _logger.LogWarning("The SMS provider reported a failed send for Activity {ActivityId}; no reply was delivered this turn.", activity.ItemId.SanitizeLogValue());
                        turn.Complete(MessagingTelemetry.AITurnResults.SendFailed, CrestAppsOrchardCoreTelemetry.OutcomeError);

                        break;
                    }

                    await _promptStore.CreateAsync(new AIChatSessionPrompt
                    {
                        ItemId = UniqueId.GenerateId(),
                        SessionId = chatSession.SessionId,
                        Role = ChatRole.Assistant,
                        Content = bestChoice,
                        // Stamp the reply's time. Without this it defaults to DateTime.MinValue, so every assistant
                        // message sorts ahead of every timestamped customer message when the transcript is ordered
                        // by time: the owed-reply scan then sees every customer message as still unanswered (the
                        // count only ever grows) and the model is handed a scrambled history, so it re-asks
                        // questions the customer already answered and fires repeat replies.
                        CreatedUtc = _clock.UtcNow,
                    }, cancellationToken);

                    // Commit the reply to the store NOW, while we still hold the conversation lock. Otherwise the
                    // write lands only when this background scope disposes — after the lock is released — and the
                    // next inbound turn, which acquires the lock in between, reads a transcript that does not yet
                    // include this reply, finds the just-answered message still "owed", and sends a second reply.
                    // That is exactly the growing "N customer message(s) owed" and the back-to-back assistant
                    // messages seen in a burst. Flushing inside the lock makes the reply visible to the next turn.
                    await _session.SaveChangesAsync(cancellationToken);
                    await _turnNotifier.NotifyAsync(chatSession, AIConversationTurn.AssistantRole, bestChoice, cancellationToken);

                    chatSession.LastActivityUtc = _clock.UtcNow;
                    handledTurn = true;
                    turn.Complete(MessagingTelemetry.AITurnResults.Replied);

                    if (_logger.IsEnabled(LogLevel.Information))
                    {
                        _logger.LogInformation("Sent an automated SMS reply ({ReplyLength} chars); conversation {HangupState}.", bestChoice.Length, hangupRequested ? "flagged for conclusion" : "continuing");
                    }

                    // One consolidated reply per quiet period. We confirmed just above that no new customer message is
                    // waiting, so stop here; anything the customer sends from now on is handled as the next turn once the
                    // lock is released.
                    break;
                }

                // The bridge message has been sent; move the thread to a human and conclude the automated activity so
                // the AI never replies again (the terminal-status guard at the top of HandleAsync enforces that).
                if (handledTurn && handoffRequested)
                {
                    await PerformSmsHandoffAsync(activity, profile, chatSession.SessionId, flowSettings, endpoint.Value, handoffReason, smsHandoffService, cancellationToken);
                }

                if (handledTurn && !handoffRequested)
                {
                    activity.Status = ActivityStatus.AwaitingCustomerAnswer;

                    if (OmnichannelAutomationHelper.HasNoResponseTimeout(flowSettings))
                    {
                        activity.ScheduledUtc = OmnichannelAutomationHelper.ResolveNoResponseDeadline(
                            flowSettings,
                            _clock.UtcNow);
                    }

                    await _omnichannelActivityStore.UpdateAsync(activity, cancellationToken);

                    // Measured as crestapps.deferred.sms_conversation_conclusion: it runs after the turn, so a failure in
                    // it would otherwise be only a log line.
                    DeferredWork.Add("sms_conversation_conclusion", async scope =>
                    {
                        // In a deferred task, we check the status of the converation and concluded it if needed.
                        // we use deferred task here to ensure that we don't hold current process for a longer running
                        // AI conclusion detection.

                        // Serialize the conclusion's activity reads and writes against the next inbound turn on the
                        // SAME per-conversation lock the reply loop uses. The conclusion reads the activity, decides,
                        // then writes it; without the lock a later turn could interleave and both writes hit the same
                        // YesSql document version (the optimistic-concurrency conflict that previously rolled a turn
                        // back and produced a duplicate reply). Holding it across the AI call also means a new customer
                        // reply is not composed while we are still deciding whether the conversation has concluded.
                        var deferredLock = scope.ServiceProvider.GetRequiredService<ILocalLock>();

                        var (conclusionLocker, conclusionLocked) = await deferredLock.TryAcquireLockAsync(
                            $"SMS_CONVERSATION_{chatSession.SessionId}",
                            TimeSpan.FromSeconds(90),
                            TimeSpan.FromMinutes(2));

                        if (!conclusionLocked)
                        {
                            return;
                        }

                        await using var conclusionLockScope = conclusionLocker;

                        var store = scope.ServiceProvider.GetRequiredService<IOmnichannelActivityStore>();
                        var actionCatalog = scope.ServiceProvider.GetRequiredService<ISourceCatalog<SubjectAction>>();
                        var dispositionCatalog = scope.ServiceProvider.GetRequiredService<ICatalog<OmnichannelDisposition>>();

                        var clientFactory = scope.ServiceProvider.GetRequiredService<IAIClientFactory>();
                        var deploymentManager = scope.ServiceProvider.GetRequiredService<IAIDeploymentManager>();
                        var completionContextBuilder = scope.ServiceProvider.GetRequiredService<IAICompletionContextBuilder>();

                        var deferredPromptStore = scope.ServiceProvider.GetRequiredService<IAIChatSessionPromptStore>();
                        var allActions = await actionCatalog.GetAllAsync();
                        var subjectDispositionIds = allActions
                            .Where(a => string.Equals(a.SubjectContentType, activity.SubjectContentType, StringComparison.OrdinalIgnoreCase))
                            .Select(a => a.DispositionId)
                            .Where(id => !string.IsNullOrEmpty(id))
                            .Distinct()
                            .ToList();
                        var dispositions = await dispositionCatalog.GetAsync(subjectDispositionIds);

                        var conclusionPrompt = await _aiTemplateService.RenderAsync(SmsConclusionAnalysisPromptId);
                        var conclusionContext = await completionContextBuilder.BuildAsync(profile, context =>
                        {
                            context.SystemMessage = conclusionPrompt;
                            context.DisableTools = true;
                        });

                        var deployment = await deploymentManager.ResolveSlotAsync(
                            AIDeploymentSlotNames.Chat,
                            deploymentName: conclusionContext.ChatDeploymentName);

                        if (deployment == null)
                        {
                            return;
                        }

                        var client = await clientFactory.CreateChatClientAsync(deployment, builder => builder.UseDefaultResilience().UseUsageLabels(contextType: AIUsageCategories.Sms, purpose: AIUsageFeaturePurposes.ConversationConclusion));

                        var contentManager = scope.ServiceProvider.GetRequiredService<IContentManager>();
                        var contentDefinitionManager = scope.ServiceProvider.GetRequiredService<IContentDefinitionManager>();
                        var contactMethods = scope.ServiceProvider.GetRequiredService<IContactMethodsAccessor>();
                        var contactMethodsWriter = scope.ServiceProvider.GetRequiredService<IContactMethodsWriter>();

                        ContentItem subject = null;
                        ContentItem contact = null;

                        // The subject's TextField fields are the only structure the model may set; it is shown their keys
                        // ("Part.Field") and asked to return values, rather than authoring a content item (which produced
                        // shapes the field editors could not read and never persisted).
                        var subjectTextFields = activity.AllowAIToUpdateSubject && !string.IsNullOrWhiteSpace(activity.SubjectContentType)
                            ? OmnichannelSubjectWriter.GetSubjectTextFields(await contentDefinitionManager.GetTypeDefinitionAsync(activity.SubjectContentType))
                            : [];

                        var sessionPrompts = await deferredPromptStore.GetPromptsAsync(chatSession.SessionId);

                        // The load may let the AI convert a lead it qualified. Only an open lead can be converted, so
                        // the record is read to check, and the model is told it is talking to a lead only then.
                        LeadAIConversionSettings leadConversion = null;

                        if (activity.TryGet<LeadAIConversionSettings>(out var storedLeadConversion) && storedLeadConversion.Enabled)
                        {
                            contact ??= await GetContactAsync(contentManager, activity);

                            if (!LeadAIConversion.TryGetSettings(activity, contact, out leadConversion))
                            {
                                leadConversion = null;
                            }
                        }

                        // Customers speak in local time ("tomorrow at 3pm"), so the model also gets the site's
                        // local time and offset to resolve relative times against before writing them as UTC.
                        var localClock = scope.ServiceProvider.GetService<ILocalClock>();
                        var localNow = localClock is null ? new DateTimeOffset(_clock.UtcNow) : await localClock.GetLocalNowAsync();

                        // Only what was said: a prompt also keeps what the tools returned, which is not for the notes.
                        var conversation = sessionPrompts.Select(prompt => new { prompt.Role, prompt.Content, prompt.IsGeneratedPrompt, prompt.CreatedUtc });

                        var userPrompt = $"""

                        Current UTC time: {_clock.UtcNow:O}
                        Current local date and time: {localNow.ToString("dddd yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture)}
                        Chat Summary: {JsonSerializer.Serialize(conversation)}
                        Subject Goal: {flowSettings.SubjectGoal}
                        List of Dispositions: {JsonSerializer.Serialize(SubjectDispositionGuidance.Describe(dispositions, allActions, activity.SubjectContentType))}

                        Decide whether the conversation has genuinely ended. Set Concluded to true ONLY when the exchange is clearly over: the agent has said goodbye or sent a closing message, or the customer has opted out, declined, or stopped engaging. Do NOT conclude while the agent is still asking a question or waiting for the customer to answer or confirm something (for example, right after the agent asked "is that correct?" the conversation is NOT concluded). When Concluded is true, select the single best DispositionId from the list above.
                        Always return Notes: a concise plain-text summary of the outcome to store on the account.
                        If, and only if, the customer clearly agreed to be contacted again at a specific time, set CallbackAtUtc to that moment as an absolute UTC timestamp (ISO 8601), resolving any relative or local time the customer gives against the current local date and time above (including its UTC offset) and converting it to UTC; otherwise leave CallbackAtUtc null.
                        If a follow-up is warranted, set NextActivityNotes to short preparation notes for whoever handles the next activity; otherwise leave it null.
                        {(subjectTextFields.Count > 0 ? "You are given a list of subject field keys. Return SubjectFields as a JSON object mapping the exact key shown to a short plain-text value, for any field the conversation clearly revealed; omit fields you did not learn and never invent keys." : "Do not return SubjectFields.")}
                        {(activity.AllowAIToUpdateContact ? "If, and only if, the customer clearly provided an email address for follow-up, set ContactEmail to that exact address (lowercased, no surrounding words); if it matches the current email on file or none was given, omit ContactEmail." : "Do not return ContactEmail.")}
                        {(leadConversion is not null ? LeadAIConversion.BuildInstruction(leadConversion, flowSettings.SubjectGoal) : "Do not return ConvertLead.")}

                        """;

                        if (subjectTextFields.Count > 0)
                        {
                            subject ??= await GetSubjectAsync(contentManager, activity);

                            userPrompt +=
                                $"""

                            Subject field keys: {JsonSerializer.Serialize(subjectTextFields.Select(f => $"{f.Part}.{f.Field}"))}
                            """;
                        }

                        if (activity.AllowAIToUpdateContact)
                        {
                            contact ??= await GetContactAsync(contentManager, activity);

                            userPrompt +=
                                $"""

                            Current contact email: {contactMethods.Get(contact).GetPrimaryEmailAddress() ?? "(none)"}
                            """;
                        }

                        var transcript = new List<ChatMessage>
                        {
                        new (ChatRole.System, conclusionPrompt),
                        new (ChatRole.User, userPrompt),
                        };

                        var result = await client.GetResponseAsync<ConverationConclusionResult>(transcript, _jsonSerializerOptions.SerializerOptions);

                        if (result.Result is not null)
                        {
                            OmnichannelActivity omnichannelActivity = null;

                            // Gated, field-aware subject write-back: set only known TextField fields, into their real Text
                            // structure, instead of merging a model-authored content item.
                            if (activity.AllowAIToUpdateSubject && subject is not null &&
                                OmnichannelSubjectWriter.ApplySubjectFields(subject, result.Result.SubjectFields, subjectTextFields))
                            {
                                omnichannelActivity ??= await store.FindByIdAsync(activity.ItemId);

                                omnichannelActivity.Subject = subject;

                                // Update the activity with the new subject since the converation may not be concluded.
                                await store.UpdateAsync(omnichannelActivity);
                            }

                            // Gated contact write-back: upsert only a captured email through the contact type's
                            // contact-methods writer instead of deep-merging a model-authored content item.
                            if (activity.AllowAIToUpdateContact && contact is not null &&
                                await OmnichannelSubjectWriter.TryApplyContactEmailAsync(contactMethodsWriter, contact, result.Result.ContactEmail))
                            {
                                await contentManager.UpdateAsync(contact);
                            }

                            if (result.Result.Concluded || hangupRequested)
                            {
                                if (flowSettings.RequireDisposition && string.IsNullOrEmpty(result.Result.DispositionId))
                                {
                                    _logger.LogWarning("The automated SMS conversation for Activity {ActivityId} reported concluded without a disposition, but its subject flow requires one. The activity is left open so the required-disposition policy is not bypassed; it will close through the existing no-response timeout or opt-out paths.", activity.ItemId.SanitizeLogValue());
                                }
                                else
                                {
                                    var clock = scope.ServiceProvider.GetRequiredService<IClock>();
                                    var executor = scope.ServiceProvider.GetRequiredService<ISubjectActionExecutor>();

                                    omnichannelActivity ??= await store.FindByIdAsync(activity.ItemId);

                                    // Another writer (a concurrent turn or an earlier conclusion) may have already closed
                                    // this activity; don't re-complete or clobber it.
                                    if (omnichannelActivity is null ||
                                        omnichannelActivity.Status is ActivityStatus.Completed
                                            or ActivityStatus.Cancelled
                                            or ActivityStatus.Failed
                                            or ActivityStatus.Purged)
                                    {
                                        return;
                                    }

                                    omnichannelActivity.Status = ActivityStatus.Completed;

                                    if (_logger.IsEnabled(LogLevel.Information))
                                    {
                                        _logger.LogInformation("Concluding automated SMS conversation for Activity {ActivityId} with disposition {DispositionId}.", activity.ItemId.SanitizeLogValue(), (result.Result.DispositionId ?? "(none)").SanitizeLogValue());
                                    }

                                    omnichannelActivity.CompletedUtc = clock.UtcNow;

                                    omnichannelActivity.DispositionId = result.Result.DispositionId;

                                    omnichannelActivity.CompletedById = omnichannelActivity.AssignedToId;
                                    omnichannelActivity.CompletedByUsername = omnichannelActivity.AssignedToUsername;
                                    ActivityDispositionActors.Stamp(omnichannelActivity, ActivityDispositionActor.AIAgent);

                                    // Always notate the account on conclusion, mirroring the voice channel: the AI summary
                                    // becomes the activity notes, falling back to a default line when the model returned none.
                                    omnichannelActivity.Notes = string.IsNullOrWhiteSpace(result.Result.Notes)
                                        ? "Automated AI SMS conversation completed."
                                        : result.Result.Notes.Trim();

                                    await store.UpdateAsync(omnichannelActivity);

                                    subject ??= await GetSubjectAsync(contentManager, activity);
                                    contact ??= await GetContactAsync(contentManager, activity);

                                    // The AI judged the lead qualified and the load allows it to convert: the lead
                                    // becomes a contact before the disposition's actions run, so follow-ups land on the
                                    // contact. A failed conversion leaves the lead as it was and the actions still run.
                                    if (leadConversion is not null && result.Result.ConvertLead == true)
                                    {
                                        contact = await ConvertQualifiedLeadAsync(scope.ServiceProvider, omnichannelActivity, contact, leadConversion) ?? contact;
                                    }

                                    var dispositionObj = dispositions.FirstOrDefault(d => d.ItemId == result.Result.DispositionId);

                                    // Carry the AI-detected callback time and follow-up notes into the disposition's
                                    // follow-up actions (TryAgain / NewActivity). The executor keys the follow-up activity's
                                    // schedule date and instructions by subject-action id, so map both onto every follow-up
                                    // action of the selected disposition. When the AI returned neither, the executor keeps
                                    // its own defaults (the action's default schedule window and fallback instructions).
                                    Dictionary<string, DateTime?> actionScheduleDates = null;
                                    Dictionary<string, string> actionPreparationNotes = null;

                                    if (dispositionObj is not null &&
                                        (result.Result.CallbackAtUtc.HasValue || !string.IsNullOrWhiteSpace(result.Result.NextActivityNotes)))
                                    {
                                        var followUpActionIds = allActions
                                            .Where(a => string.Equals(a.SubjectContentType, activity.SubjectContentType, StringComparison.OrdinalIgnoreCase)
                                                     && string.Equals(a.DispositionId, dispositionObj.ItemId, StringComparison.OrdinalIgnoreCase)
                                                     && (string.Equals(a.Source, OmnichannelConstants.ActionTypes.TryAgain, StringComparison.OrdinalIgnoreCase)
                                                      || string.Equals(a.Source, OmnichannelConstants.ActionTypes.NewActivity, StringComparison.OrdinalIgnoreCase)))
                                            .Select(a => a.ItemId)
                                            .ToList();

                                        if (followUpActionIds.Count > 0)
                                        {
                                            if (result.Result.CallbackAtUtc.HasValue)
                                            {
                                                var callbackUtc = DateTime.SpecifyKind(result.Result.CallbackAtUtc.Value, DateTimeKind.Utc);
                                                actionScheduleDates = followUpActionIds.ToDictionary(id => id, _ => (DateTime?)callbackUtc);
                                            }

                                            if (!string.IsNullOrWhiteSpace(result.Result.NextActivityNotes))
                                            {
                                                var prep = result.Result.NextActivityNotes.Trim();
                                                actionPreparationNotes = followUpActionIds.ToDictionary(id => id, _ => prep);
                                            }
                                        }
                                    }

                                    // Only with a disposition in hand. The model can return an id that is not in
                                    // the offered list, or none at all when it is not required, and a subject with
                                    // no actions configured offers an empty list to begin with -- all three arrive
                                    // here as null, and the executor rejects null by throwing. That exception is
                                    // raised inside a deferred background scope, after the conclusion has written
                                    // the outcome but before the scope commits, so the conversation is left open
                                    // with no disposition, no notes and no follow-up, and the only trace is a
                                    // stack in the log. Both sibling call sites already guard this; this one did
                                    // not. Nothing to act on is not a failure -- it is a call with no follow-up.
                                    if (dispositionObj is not null)
                                    {
                                        await executor.ExecuteAsync(new SubjectActionExecutionContext
                                        {
                                            Activity = omnichannelActivity,
                                            Contact = contact,
                                            Subject = subject,
                                            Disposition = dispositionObj,
                                            ActionScheduleDates = actionScheduleDates,
                                            ActionPreparationNotes = actionPreparationNotes,
                                        });
                                    }
                                }
                            }
                        }
                    });

                    await _session.SaveAsync(chatSession, cancellationToken: cancellationToken);
                }
            }

            await _session.SaveAsync(chatSession, cancellationToken: cancellationToken);
        }
        catch (OperationCanceledException) when (generationToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // A newer inbound message for this same conversation superseded this turn: it cancelled this generation
            // and will compose the single consolidated reply against the fuller transcript. Stop quietly.
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug("SMS reply generation for session {SessionId} was superseded by a newer inbound message.", chatSession.SessionId.SanitizeLogValue());
            }

            if (!turn.IsCompleted)
            {
                turn.Complete(MessagingTelemetry.AITurnResults.Superseded, CrestAppsOrchardCoreTelemetry.OutcomeCancelled);
            }
        }
        catch (Exception ex) when (!turn.IsCompleted)
        {
            turn.Fail(ex);

            throw;
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.AITurnEnded(activity.ItemId.SanitizeLogValue(), turn.Result, (long)turn.Elapsed.TotalMilliseconds);
        }
    }

    // Keeps what the tools did with the customer's message the reply is for. Committed at once, while the conversation lock is
    // held: the reply still has to be "typed" and sent, and a restart in between must not lose what already happened.
    private async Task RecordToolRunsAsync(AIChatSessionPrompt answeredPrompt, ConcurrentQueue<AIToolRun> toolRuns, CancellationToken cancellationToken)
    {
        if (answeredPrompt is null || toolRuns.IsEmpty)
        {
            return;
        }

        // Read again: a tool that saved the session made it forget the message, and saving the copy read before the tool ran
        // would then store the customer's message a second time.
        var prompt = (await _promptStore.GetPromptsAsync(answeredPrompt.SessionId))
            .FirstOrDefault(stored => stored.ItemId == answeredPrompt.ItemId);

        if (prompt is null)
        {
            return;
        }

        SmsToolRuns.Add(prompt, toolRuns);
        await _promptStore.UpdateAsync(prompt, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }

    // Hands the automated SMS conversation off to a live agent: it hydrates the human thread with the transcript
    // (via the resolved SMS handoff service) and, on success, concludes the automated activity as handed-off so the
    // AI never replies again. On failure it leaves the activity awaiting the customer so the conversation is not
    // stranded after the bridge message was already sent.
    private async Task PerformSmsHandoffAsync(
        OmnichannelActivity activity,
        AIProfile profile,
        string sessionId,
        SubjectFlowSettings flowSettings,
        string serviceAddress,
        string reason,
        IOmnichannelHandoffService handoffService,
        CancellationToken cancellationToken)
    {
        var conversation = (await _promptStore.GetPromptsAsync(sessionId))
            .Where(prompt => !prompt.IsGeneratedPrompt)
            .ToList();

        // Each turn carries its prompt id, and each customer text its provider message id, so the human thread
        // recognises a message it already holds instead of importing it a second time.
        var prompts = SmsHandoffTranscript.Build(conversation);

        // Warm context for the agent taking over: a short AI-written summary of what happened. Best-effort — a
        // summary failure must never block the handoff.
        var summary = await GenerateHandoffSummaryAsync(profile, conversation, activity, cancellationToken);

        OmnichannelHandoffResult result;

        try
        {
            result = await handoffService.RequestHandoffAsync(new OmnichannelHandoffRequest
            {
                Activity = activity,
                TargetQueueId = flowSettings.HandoffQueueId,
                Reason = string.IsNullOrWhiteSpace(reason)
                    ? "The automated assistant escalated the conversation to a live agent."
                    : reason,
                Summary = summary,
                ServiceAddress = serviceAddress,
                ContactAddress = activity.PreferredDestination,
                Transcript = prompts,
            }, cancellationToken);

            MessagingTelemetry.RecordAIHandoff(
                OmnichannelConstants.Channels.Sms,
                result.Succeeded ? MessagingTelemetry.HandoffResults.HandedOff : MessagingTelemetry.HandoffResults.Failed);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "The SMS handoff for Activity {ActivityId} threw; leaving the conversation open.", activity.ItemId.SanitizeLogValue());
            MessagingTelemetry.RecordAIHandoff(OmnichannelConstants.Channels.Sms, MessagingTelemetry.ResultError);
            result = OmnichannelHandoffResult.Failure(ex.Message);
        }

        if (!result.Succeeded)
        {
            // The bridge message was already sent, but there is no human thread to continue in. Keep the activity
            // awaiting the customer so the automated agent can still respond rather than going silent.
            _logger.LogWarning("The SMS handoff for Activity {ActivityId} did not complete: {Reason}. The conversation stays with the automated agent.", activity.ItemId.SanitizeLogValue(), result.Message);

            activity.Status = ActivityStatus.AwaitingCustomerAnswer;

            if (OmnichannelAutomationHelper.HasNoResponseTimeout(flowSettings))
            {
                activity.ScheduledUtc = OmnichannelAutomationHelper.ResolveNoResponseDeadline(flowSettings, _clock.UtcNow);
            }

            await _omnichannelActivityStore.UpdateAsync(activity, cancellationToken);

            return;
        }

        // Conclude the automated activity as handed off. This is a distinct terminal path from a natural conclusion:
        // no disposition executor runs, and the terminal reason lets reporting separate escalations from bot-contained
        // conversations.
        activity.Status = ActivityStatus.Completed;
        activity.CompletedUtc = _clock.UtcNow;
        activity.TerminalReasonCode = OmnichannelConstants.TerminalReasons.HandedOffToAgent;
        activity.AiEscalated = true;
        activity.CompletedById = activity.AssignedToId;
        activity.CompletedByUsername = activity.AssignedToUsername;
        ActivityDispositionActors.Stamp(activity, ActivityDispositionActor.AIAgent);

        if (string.IsNullOrWhiteSpace(activity.Notes))
        {
            activity.Notes = "The automated SMS conversation was handed off to a live agent.";
        }

        await _omnichannelActivityStore.UpdateAsync(activity, cancellationToken);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Concluded automated SMS Activity {ActivityId} as handed off to a live agent (conversation {ConversationId}).", activity.ItemId.SanitizeLogValue(), (result.ConversationId ?? "(none)").SanitizeLogValue());
        }
    }

    // Produces a short, plain-text summary of the conversation for the agent taking over. Best-effort: any failure
    // returns null so the handoff proceeds without a summary.
    private async Task<string> GenerateHandoffSummaryAsync(
        AIProfile profile,
        List<AIChatSessionPrompt> conversation,
        OmnichannelActivity activity,
        CancellationToken cancellationToken)
    {
        const string summaryPrompt =
            "You are handing this SMS conversation to a human agent. In 2-3 short sentences of plain text (no " +
            "preamble, labels, or quotes), summarize for the agent what the customer wants, the key facts they " +
            "shared, and why they are being transferred.";

        try
        {
            var context = await _completionContextBuilder.BuildAsync(profile, builder =>
            {
                builder.SystemMessage = summaryPrompt;
                builder.DisableTools = true;
            }, cancellationToken);

            var deployment = await _deploymentManager.ResolveSlotAsync(
                AIDeploymentSlotNames.Chat,
                deploymentName: context.ChatDeploymentName,
                cancellationToken: cancellationToken);

            if (deployment is null)
            {
                return null;
            }

            var client = await _aiClientFactory.CreateChatClientAsync(deployment, builder => builder.UseDefaultResilience().UseUsageLabels(contextType: AIUsageCategories.Sms, purpose: AIUsageFeaturePurposes.HandoffSummary));

            var messages = new List<ChatMessage> { new(ChatRole.System, summaryPrompt) };
            messages.AddRange(conversation.Select(prompt => new ChatMessage(prompt.Role, prompt.Content)));

            var response = await client.GetResponseAsync(messages, cancellationToken: cancellationToken);

            return response?.Text?.Trim();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to generate an SMS handoff summary for Activity {ActivityId}; continuing without one.", activity.ItemId.SanitizeLogValue());

            return null;
        }
    }

    private async Task<SubjectFlowSettings> FindFlowSettingsAsync(
        string subjectContentType,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(subjectContentType))
        {
            return null;
        }

        return await _subjectFlowSettingsService.FindConfiguredFlowSettingsAsync(subjectContentType, cancellationToken);
    }

    // A conversation an entry point's AI agent started can have no subject, and a text from an unknown number no contact.
    private static async Task<ContentItem> GetSubjectAsync(IContentManager contentManager, OmnichannelActivity activity)
        => activity.Subject ?? (string.IsNullOrWhiteSpace(activity.SubjectContentType)
            ? null
            : await contentManager.NewAsync(activity.SubjectContentType));

    private static async Task<ContentItem> GetContactAsync(IContentManager contentManager, OmnichannelActivity activity)
        => string.IsNullOrWhiteSpace(activity.ContactContentItemId)
            ? null
            : await contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Latest);

    private async Task<bool> StartAIConversationAsync(OmnichannelMessage message, OmnichannelChannelEndpoint endpoint, CancellationToken cancellationToken)
    {
        foreach (var starter in _aiConversationStarters)
        {
            if (await starter.TryStartAsync(message, endpoint, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    private async Task ApplySmsOptOutAsync(
        OmnichannelActivity activity,
        CancellationToken cancellationToken)
    {
        var contact = await GetContactAsync(_contentManager, activity);

        if (contact is null)
        {
            _logger.LogWarning("Unable to update Do not SMS for Activity {ActivityId} because contact {ContactContentItemId} was not found.", activity.ItemId.SanitizeLogValue(), activity.ContactContentItemId.SanitizeLogValue());
        }
        else
        {
            contact.Alter<OmnichannelContactPart>(part =>
            {
                part.SetDoNotSms(true, _clock.UtcNow);
            });

            await _contentManager.UpdateAsync(contact);

            MessagingTelemetry.RecordOptOut(OmnichannelConstants.Channels.Sms, MessagingTelemetry.OptOutSources.AutomatedConversation, optedOut: true);
        }

        activity.Status = ActivityStatus.Cancelled;

        if (string.IsNullOrWhiteSpace(activity.Notes))
        {
            activity.Notes = "The automated SMS activity was cancelled because the contact requested SMS opt-out.";
        }

        await _omnichannelActivityStore.UpdateAsync(activity, cancellationToken);
    }

    // Field-aware subject/contact write-back. This mirrors the voice channel's approach (in
    // TelnyxAiVoiceConversationHandler): write only known TextField fields into their real Text structure, and upsert
    // a captured email into the ContactMethods bag, instead of merging a model-authored content item (which the
    // editors could not read and never persisted). Kept private here to avoid coupling the SMS module to Telnyx;
    // consolidating both into a shared Omnichannel helper is a worthwhile future cleanup.

    // Returns the customer (user) messages that trail the transcript after the last assistant reply — i.e. the
    // messages the automated agent has not answered yet. An empty result means the last thing said was the agent's
    // own reply, so nothing is owed and the conversation should not send again on its own. The initial outbound is
    // stored as an assistant message, so this is well-defined from the very first turn.
    private async Task<bool> ShouldRespondAsync(
        AIProfile profile,
        List<ChatMessage> conversation,
        OmnichannelActivity activity,
        CancellationToken cancellationToken)
    {
        try
        {
            var context = await _completionContextBuilder.BuildAsync(profile, builder =>
            {
                builder.SystemMessage = ShouldRespondPrompt;
                builder.DisableTools = true;
            }, cancellationToken);

            var deployment = await _deploymentManager.ResolveSlotAsync(
                AIDeploymentSlotNames.Chat,
                deploymentName: context.ChatDeploymentName,
                cancellationToken: cancellationToken);

            if (deployment is null)
            {
                MessagingTelemetry.RecordRespondDecision(OmnichannelConstants.Channels.Sms, MessagingTelemetry.RespondDecisions.Fallback);

                return true;
            }

            var client = await _aiClientFactory.CreateChatClientAsync(deployment, builder => builder.UseDefaultResilience().UseUsageLabels(contextType: AIUsageCategories.Sms, purpose: AIUsageFeaturePurposes.ReplyDecision));

            var messages = new List<ChatMessage>
            {
                new (ChatRole.System, ShouldRespondPrompt),
            };

            messages.AddRange(conversation);

            var decision = await client.GetResponseAsync<ShouldRespondResult>(messages, _jsonSerializerOptions.SerializerOptions, cancellationToken: cancellationToken);

            if (decision.Result is { ShouldRespond: false })
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug("Skipping an SMS reply for Activity {ActivityId} because a reply was judged unwarranted. Reason: {Reason}", activity.ItemId.SanitizeLogValue(), decision.Result.Reason);
                }

                MessagingTelemetry.RecordRespondDecision(OmnichannelConstants.Channels.Sms, MessagingTelemetry.RespondDecisions.Skip);

                return false;
            }

            MessagingTelemetry.RecordRespondDecision(OmnichannelConstants.Channels.Sms, MessagingTelemetry.RespondDecisions.Respond);

            return true;
        }
        catch (Exception ex)
        {
            // Fail open: if the decision cannot be made, reply as normal rather than going silent on the customer.
            _logger.LogWarning(ex, "The should-respond evaluation failed for Activity {ActivityId}; replying by default.", activity.ItemId.SanitizeLogValue());

            // A turn a newer message superseded made no decision; the turn records that it was superseded.
            if (!cancellationToken.IsCancellationRequested)
            {
                MessagingTelemetry.RecordRespondDecision(OmnichannelConstants.Channels.Sms, MessagingTelemetry.RespondDecisions.Fallback);
            }

            return true;
        }
    }

    private static List<AIChatSessionPrompt> GetTrailingUserMessages(List<AIChatSessionPrompt> conversation)
    {
        var pending = new List<AIChatSessionPrompt>();

        if (conversation is null)
        {
            return pending;
        }

        for (var i = conversation.Count - 1; i >= 0; i--)
        {
            var prompt = conversation[i];

            if (prompt.Role == ChatRole.Assistant)
            {
                break;
            }

            if (prompt.Role == ChatRole.User)
            {
                pending.Add(prompt);
            }
        }

        pending.Reverse();

        return pending;
    }

    private sealed class ShouldRespondResult
    {
        /// <summary>
        /// Gets or sets a value indicating whether the agent should send a reply to the customer's latest message now.
        /// </summary>
        public bool ShouldRespond { get; set; }

        /// <summary>
        /// Gets or sets a short reason for the decision.
        /// </summary>
        public string Reason { get; set; }
    }

    /// <summary>
    /// Converts a lead the AI judged qualified at the end of an automated conversation, the way the Convert Lead
    /// subject action does. Returns the contact, or <see langword="null"/> when the lead was not converted.
    /// </summary>
    /// <param name="services">The conclusion scope's services.</param>
    /// <param name="activity">The completed activity.</param>
    /// <param name="lead">The lead.</param>
    /// <param name="settings">The load's AI conversion settings.</param>
    private async Task<ContentItem> ConvertQualifiedLeadAsync(
        IServiceProvider services,
        OmnichannelActivity activity,
        ContentItem lead,
        LeadAIConversionSettings settings)
    {
        // Without the CRM feature there is nothing to convert with.
        var converter = services.GetService<IUnattendedLeadConverter>();

        if (converter is null || lead is null)
        {
            return null;
        }

        var result = await converter.ConvertAsync(lead, LeadAIConversion.CreateRequest(activity, settings));

        if (!result.Succeeded)
        {
            _logger.LogWarning(
                "The AI qualified the lead of automated SMS activity {ActivityId}, but the lead could not be converted: {Errors}",
                activity.ItemId.SanitizeLogValue(),
                string.Join(" ", result.Errors));

            return null;
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "The AI qualified and converted the lead of automated SMS activity {ActivityId} ({ContactMode} contact).",
                activity.ItemId.SanitizeLogValue(),
                result.ContactCreated ? "new" : "existing");
        }

        return result.Contact;
    }

    private sealed class ConverationConclusionResult
    {
        /// <summary>
        /// Gets or sets the concluded.
        /// </summary>
        public bool Concluded { get; set; }

        /// <summary>
        /// Gets or sets the disposition id.
        /// </summary>
        public string DispositionId { get; set; }

        /// <summary>
        /// Gets or sets a concise summary of the conversation outcome, stored as the notes on the completed
        /// activity so a dispositioned conversation is always notated.
        /// </summary>
        public string Notes { get; set; }

        /// <summary>
        /// Gets or sets the absolute UTC date and time the customer clearly agreed to be contacted again, when
        /// one was established; otherwise null. It schedules the follow-up activity the disposition creates.
        /// </summary>
        public DateTime? CallbackAtUtc { get; set; }

        /// <summary>
        /// Gets or sets short preparation notes for the follow-up activity the disposition creates, when a
        /// follow-up is warranted; otherwise null.
        /// </summary>
        public string NextActivityNotes { get; set; }

        /// <summary>
        /// Gets or sets the subject field values the AI captured, keyed by the "Part.Field" path shown to it, when
        /// allowed. Null otherwise.
        /// </summary>
        public Dictionary<string, string> SubjectFields { get; set; }

        /// <summary>
        /// Gets or sets the email address the customer provided for follow-up, when allowed. Null otherwise.
        /// </summary>
        public string ContactEmail { get; set; }

        /// <summary>
        /// Gets or sets whether the AI judged the lead qualified and asks to convert it, when allowed. Null otherwise.
        /// </summary>
        public bool? ConvertLead { get; set; }
    }
}
