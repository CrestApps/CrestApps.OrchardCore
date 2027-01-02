using System.Security.Claims;
using System.Threading.Channels;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Chat.AGUI;
using CrestApps.Core.AI.Chat.Hubs;
using CrestApps.Core.AI.Chat.Models;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Exceptions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.ResponseHandling;
using CrestApps.Core.AI.Security;
using CrestApps.Core.AI.Services;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Chat.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Users;
using Cysharp.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Chat.Hubs;

/// <summary>
/// OrchardCore-specific AI chat hub. Inherits all behavior from <see cref="AIChatHubCore"/>
/// and overrides hooks to integrate with OrchardCore's scoping, authorization, localization,
/// analytics, and citation systems.
/// </summary>
/// <remarks>
/// This hub intentionally does not carry a blanket <c>[Authorize]</c>. Access is enforced
/// per profile by <see cref="AuthorizeProfileAsync"/> (which checks
/// <see cref="AIPermissions.QueryAnyAIProfile"/> against the specific profile), so a site can
/// grant the Anonymous role access to public profiles. A class-level <c>[Authorize]</c> would
/// reject the SignalR negotiate for anonymous callers before that per-profile check runs, which
/// breaks anonymous chat and the external chat widget hosted in a third-party iframe (where auth
/// cookies are not available). <see cref="AllowAnonymousAttribute"/> is applied explicitly so a
/// future change that secures hubs globally does not silently re-break anonymous access.
/// </remarks>
[AllowAnonymous]
[NotUserActivity]
public partial class AIChatHub : AIChatHubCore<IAIChatHubClient>
{
    // What the address of the hub says when the page was made for a signed-in person.
    private const string SignedInQueryKey = "signedIn";

    private readonly IStringLocalizer S;

    // Whether the last check found the sign-in still valid. A hub object serves one call, so it is that call's answer.
    private bool _isSignInCurrent = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIChatHub"/> class.
    /// </summary>
    /// <param name="services">The service provider for resolving dependencies.</param>
    /// <param name="clock">The clock for obtaining the current UTC time.</param>
    /// <param name="logger">The logger instance.</param>
    /// <param name="stringLocalizer">The string localizer for this hub.</param>
    public AIChatHub(
        IServiceProvider services,
        TimeProvider timeProvider,
        ILogger<AIChatHub> logger,
        IStringLocalizer<AIChatHub> stringLocalizer)
        : base(services, timeProvider, logger)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the hub's address for a page. The page of a signed-in person says so, and the hub then refuses the page's
    /// connection once nobody is signed in any more.
    /// </summary>
    /// <param name="httpContext">The HTTP context of the page.</param>
    /// <returns>The address.</returns>
    public static string GetUrl(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var url = SignalRHubRoutes.GetTenantAwareHubUrl<AIChatHub>(httpContext);

        return httpContext.User.Identity?.IsAuthenticated == true ? $"{url}?{SignedInQueryKey}=true" : url;
    }

    /// <summary>
    /// Refuses the connection of a signed-in person's page after their session ended. The page connects again on its own,
    /// and without this it came back as a visitor: a profile that visitors may use then answered in a new conversation,
    /// and the person's own was left behind without a word. The page asks about its session when a connection closes, so
    /// it needs no message, and an exception would log an error for every chat that sat idle.
    /// </summary>
    public override Task OnConnectedAsync()
    {
        if (Context.User?.Identity?.IsAuthenticated != true &&
            Context.GetHttpContext()?.Request.Query.ContainsKey(SignedInQueryKey) == true)
        {
            Context.Abort();

            return Task.CompletedTask;
        }

        return base.OnConnectedAsync();
    }

    /// <summary>
    /// Uses <c>ShellScope.UsingChildScopeAsync</c> so each hub invocation gets
    /// its own <c>ISession</c> / <c>IDocumentStore</c> lifecycle with proper
    /// commit/rollback on disposal.
    /// </summary>
    protected override Task ExecuteInScopeAsync(Func<IServiceProvider, Task> action)
        => ShellScope.UsingChildScopeAsync(scope => action(scope.ServiceProvider));

    protected override async Task<bool> AuthorizeProfileAsync(IServiceProvider services, AIProfile profile)
    {
        var accessEvaluator = services.GetRequiredService<AIChatProfileAccessEvaluator>();

        // The caller is the one of the connection. Its HttpContext is not read here: a turn can outlive the request, and
        // reading a request that ended throws.
        var user = Context.User;

        // The connection keeps the user from when it opened. The check goes on when the connection has ended, as the turn does.
        _isSignInCurrent = await services.GetRequiredService<IAIUserSignInCheck>().IsCurrentAsync(user, CancellationToken.None);

        return _isSignInCurrent && await accessEvaluator.CanAccessProfileAsync(user, profile);
    }

    /// <inheritdoc/>
    protected override Task HandleRunAgentAsync(AGUIChatTurn turn, IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(turn);

        turn.Events.ToolDisplayTextResolver = CreateToolDisplayTextResolver(services, turn.Events.ToolDisplayTextResolver, Logger);

        return base.HandleRunAgentAsync(turn, services, cancellationToken);
    }

    /// <summary>
    /// Creates what finds the title of a tool call: the agent's title, else the title of the registered tool, so a tool
    /// card shows "Delete content item" rather than <c>deleteContent</c>. The title goes with the call and only when the
    /// tool may be offered to the caller, so neither the page nor the chat names a tool the caller can't use.
    /// </summary>
    /// <param name="services">The services of the run.</param>
    /// <param name="agentTitleResolver">What finds the title of an agent, or <see langword="null"/>.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The resolver.</returns>
    internal static Func<string, CancellationToken, ValueTask<string>> CreateToolDisplayTextResolver(
        IServiceProvider services,
        Func<string, CancellationToken, ValueTask<string>> agentTitleResolver,
        ILogger logger)
    {
        return async (toolName, cancellationToken) =>
        {
            if (agentTitleResolver is not null && await agentTitleResolver(toolName, cancellationToken) is { Length: > 0 } agentTitle)
            {
                return agentTitle;
            }

            // A tool registered without a title has its name as the title; the chat makes a readable text of a name itself.
            if (services.GetService<IOptions<AIToolDefinitionOptions>>()?.Value.TryGetTool(toolName, out var definition) != true ||
                string.IsNullOrWhiteSpace(definition.Title) ||
                string.Equals(definition.Title, definition.Name, StringComparison.Ordinal))
            {
                return null;
            }

            try
            {
                return await services.IsAIToolOfferedAsync(AIToolAccessSubject.ForDefinition(definition), cancellationToken)
                    ? definition.Title
                    : null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "The title of an AI tool could not be read; its call shows the tool's name.");

                return null;
            }
        };
    }

    /// <inheritdoc/>
    protected override string GetPromptBlockedMessage()
        => S["Your message could not be processed. Please rephrase and try again."].Value;

    /// <inheritdoc/>
    protected override string GetOutputBlockedMessage()
        => S["I'm unable to provide a response to that request. Please try a different question."].Value;

    /// <summary>
    /// Loads one of the caller's sessions and sends its messages to the caller, logging why a session could not be
    /// loaded.
    /// </summary>
    /// <param name="sessionId">The session id.</param>
    /// <remarks>
    /// This follows <see cref="AIChatHubCore{TClient}.LoadSession(string)"/> step for step. The base answers every
    /// miss with the same "Session not found." error, which is right for the caller -- it must not reveal whether
    /// someone else's session exists -- but leaves nothing in the logs to tell the cases apart.
    /// <para>
    /// The lookup is user-scoped: <see cref="IAIChatSessionManager.FindAsync"/> only returns a session owned by the
    /// caller. A system-owned session (an automated SMS or voice conversation, which carries no user) therefore never
    /// loads here. The admin "Review AI conversation" page reviews those through their owning resource, renders the
    /// transcript itself and does not call this method; the log below names that case when a client still does.
    /// </para>
    /// </remarks>
    public override async Task LoadSession(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            await base.LoadSession(sessionId);

            return;
        }

        // Captured eagerly, as the base hub does: the caller context is not guaranteed once the invocation returns.
        var connectionId = Context?.ConnectionId;
        var userId = Context?.User?.FindFirstValue(ClaimTypes.NameIdentifier);

        await RunAsCallerAsync(async services =>
        {
            var sessionManager = services.GetRequiredService<IAIChatSessionManager>();
            var chatSession = await sessionManager.FindAsync(sessionId);

            if (chatSession is null)
            {
                await LogUnloadableSessionAsync(sessionManager, sessionId, userId, connectionId);
                await Clients.Caller.ReceiveError(GetSessionNotFoundMessage());

                return;
            }

            var profileManager = services.GetRequiredService<IAIProfileManager>();
            var profile = await profileManager.FindByIdAsync(chatSession.ProfileId);

            if (profile is null)
            {
                Logger.LogWarning(
                    "AI chat hub {HubMethod}: session {SessionId} references profile {ProfileId}, which no longer exists. User {UserId}, connection {ConnectionId}.",
                    nameof(LoadSession),
                    sessionId,
                    chatSession.ProfileId,
                    userId,
                    connectionId);

                await Clients.Caller.ReceiveError(GetProfileNotFoundMessage());

                return;
            }

            if (!await AuthorizeProfileAsync(services, profile))
            {
                Logger.LogWarning(
                    "AI chat hub {HubMethod}: user {UserId} is not authorized for profile {ProfileId} of session {SessionId}. Connection {ConnectionId}.",
                    nameof(LoadSession),
                    userId,
                    profile.ItemId,
                    sessionId,
                    connectionId);

                await Clients.Caller.ReceiveError(GetNotAuthorizedMessage());

                return;
            }

            // Joined before the messages are read, as in the base, so an answer that is saved in between is either read or
            // sent.
            await Groups.AddToGroupAsync(Context.ConnectionId, GetSessionGroupName(chatSession.SessionId));

            var promptStore = services.GetRequiredService<IAIChatSessionPromptStore>();
            var prompts = await promptStore.GetPromptsAsync(chatSession.SessionId);
            await Clients.Caller.LoadSession(CreateSessionPayload(chatSession, profile, prompts));

            if (Logger.IsEnabled(LogLevel.Debug))
            {
                Logger.LogDebug(
                    "AI chat hub {HubMethod}: loaded session {SessionId} of profile {ProfileId} with {MessageCount} messages for user {UserId} on connection {ConnectionId}.",
                    nameof(LoadSession),
                    sessionId,
                    profile.ItemId,
                    prompts.Count,
                    userId,
                    connectionId);
            }
        });
    }

    // Runs the work of a method this hub replaces as the caller, as the base hub's own scope does. The user accessor
    // carries the caller. Where the transport left IHttpContextAccessor empty (long polling answers each invocation on a
    // request of its own) it carries the connection's request for the invocation, since the visitor identity, and with it
    // every rate limiter's key and an anonymous visitor's sessions, are read from it.
    private Task RunAsCallerAsync(Func<IServiceProvider, Task> action)
    {
        // Captured eagerly, as the base hub does: the caller context is not guaranteed once the invocation returns.
        var user = Context?.User;
        var connectionContext = Context?.GetHttpContext();

        return ExecuteInScopeAsync(async services =>
        {
            var userAccessor = services.GetService<IUserAccessor>();

            if (userAccessor is not null)
            {
                userAccessor.User = user;
            }

            var httpContextAccessor = services.GetService<IHttpContextAccessor>();
            var setConnectionContext = httpContextAccessor is not null && httpContextAccessor.HttpContext is null && connectionContext is not null;

            if (setConnectionContext)
            {
                httpContextAccessor.HttpContext = connectionContext;
            }

            try
            {
                await action(services);
            }
            finally
            {
                if (setConnectionContext)
                {
                    httpContextAccessor.HttpContext = null;
                }
            }
        });
    }

    private async Task LogUnloadableSessionAsync(
        IAIChatSessionManager sessionManager,
        string sessionId,
        string userId,
        string connectionId)
    {
        // The unscoped lookup only classifies the miss for the log. The caller still gets the generic error.
        var storedSession = await sessionManager.FindByIdAsync(sessionId);

        if (storedSession is null)
        {
            Logger.LogWarning(
                "AI chat hub {HubMethod}: session {SessionId} does not exist. User {UserId}, connection {ConnectionId}.",
                nameof(LoadSession),
                sessionId,
                userId,
                connectionId);

            return;
        }

        if (string.IsNullOrEmpty(storedSession.UserId) && string.IsNullOrEmpty(storedSession.ClientId))
        {
            Logger.LogWarning(
                "AI chat hub {HubMethod}: session {SessionId} of profile {ProfileId} is system-owned (no user or visitor), so the user-scoped lookup cannot return it. System sessions are reviewed read-only through their owning resource and are not loaded over the hub. User {UserId}, connection {ConnectionId}.",
                nameof(LoadSession),
                sessionId,
                storedSession.ProfileId,
                userId,
                connectionId);

            return;
        }

        Logger.LogWarning(
            "AI chat hub {HubMethod}: session {SessionId} of profile {ProfileId} belongs to another owner (owner is a {OwnerKind}) and was not loaded for user {UserId}. Connection {ConnectionId}.",
            nameof(LoadSession),
            sessionId,
            storedSession.ProfileId,
            string.IsNullOrEmpty(storedSession.UserId) ? "visitor" : "user",
            userId,
            connectionId);
    }

    /// <summary>
    /// Reads an assistant message aloud, speaking only with a voice the text-to-speech deployment offers.
    /// </summary>
    /// <param name="profileId">The profile id.</param>
    /// <param name="sessionId">The session id.</param>
    /// <param name="text">The text to speak.</param>
    /// <param name="voiceName">The voice the page asked for, which is the profile's voice.</param>
    /// <remarks>
    /// This follows <see cref="AIChatHubCore{TClient}.SynthesizeSpeech(string, string, string, string)"/> step for
    /// step, except for the voice. The base sends the requested voice, then the profile's voice, then the site's
    /// default text-to-speech voice, without asking whether the deployment has it. The profile's voice is the one
    /// its calls and realtime conversations speak with, so it is often a realtime model's voice the text-to-speech
    /// provider does not know, and the synthesis then fails. <see cref="TextToSpeechVoiceSelector"/> tries the same
    /// candidates in the same order and keeps the first one the deployment offers.
    /// </remarks>
    public override async Task SynthesizeSpeech(string profileId, string sessionId, string text, string voiceName = null)
    {
        if (string.IsNullOrWhiteSpace(profileId))
        {
            await Clients.Caller.ReceiveError(GetRequiredFieldMessage(nameof(profileId)));

            return;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            await Clients.Caller.ReceiveError(GetRequiredFieldMessage(nameof(text)));

            return;
        }

        if (text.Length > MaxSpeechTextLength)
        {
            await Clients.Caller.ReceiveError(GetSpeechTextTooLongMessage());

            return;
        }

        var cancellationToken = Context.ConnectionAborted;

        try
        {
            await RunAsCallerAsync(async services =>
            {
                var profileManager = services.GetRequiredService<IAIProfileManager>();
                var profile = await profileManager.FindByIdAsync(profileId);

                if (profile is null)
                {
                    await Clients.Caller.ReceiveError(GetProfileNotFoundMessage());

                    return;
                }

                if (!await AuthorizeProfileAsync(services, profile))
                {
                    await Clients.Caller.ReceiveError(GetNotAuthorizedMessage());

                    return;
                }

                // Read-aloud is offered only by a profile that speaks: one with playback on, or in conversation mode, as
                // the chat views decide when they show the button.
                profile.TryGetSettings<ChatModeProfileSettings>(out var chatModeSettings);

                if (!await IsSpeechSynthesisEnabledAsync(services, profile))
                {
                    await Clients.Caller.ReceiveError(GetTtsNotEnabledMessage());

                    return;
                }

                // Each read-aloud reaches a provider, so it counts against the per-message limit, as in the base hub.
                var messageLimit = await EvaluateMessageRateLimitAsync(services, profile, sessionId, cancellationToken);

                if (messageLimit.IsBlocked)
                {
                    await Clients.Caller.ReceiveError(GetBlockedPromptMessage(messageLimit));

                    return;
                }

                var deploymentSettings = await GetDeploymentSettingsAsync(services);

                if (string.IsNullOrEmpty(deploymentSettings.DefaultTextToSpeechDeploymentName))
                {
                    await Clients.Caller.ReceiveError(GetNoTtsDeploymentMessage());

                    return;
                }

                var deploymentManager = services.GetRequiredService<IAIDeploymentManager>();
                var deployment = await deploymentManager.FindByNameAsync(deploymentSettings.DefaultTextToSpeechDeploymentName);

                if (deployment is null)
                {
                    await Clients.Caller.ReceiveError(GetTtsDeploymentNotFoundMessage());

                    return;
                }

                // The persona's voice comes after the profile's own, as in the base hub, and like every candidate it is
                // used only when the deployment offers it.
                var persona = await services.ResolvePersonaAsync(profile, cancellationToken);
                var voiceSelector = services.GetRequiredService<TextToSpeechVoiceSelector>();
                var effectiveVoiceName = await voiceSelector.SelectVoiceAsync(
                    deployment,
                    voiceName,
                    chatModeSettings?.VoiceName,
                    persona?.VoiceName,
                    deploymentSettings.DefaultTextToSpeechVoiceId);

                // The profile's speech settings (fallback deployment, pronunciations, speaking rate) apply to read-aloud too.
                var clientFactory = services.GetRequiredService<IAIClientFactory>();
                using var agentScope = AIAgentUsageScope.Begin(profile);
                using var textToSpeechClient = await ProfileSpeech.DecorateAsync(
                    await clientFactory.CreateTextToSpeechClientAsync(deployment),
                    ProfileSpeech.GetSettings(profile),
                    deploymentManager,
                    clientFactory,
                    Logger,
                    cancellationToken);
                await StreamSpeechAsync(textToSpeechClient, sessionId ?? string.Empty, text, effectiveVoiceName, cancellationToken);
            });
        }
        catch (Exception ex)
        {
            if (ex is OperationCanceledException)
            {
                Logger.LogDebug("Speech synthesis was cancelled.");

                return;
            }

            Logger.LogError(ex, "An error occurred while synthesizing speech.");

            try
            {
                await Clients.Caller.ReceiveError(GetSpeechSynthesisErrorMessage(ex));
            }
            catch (Exception writeEx)
            {
                Logger.LogWarning(writeEx, "Failed to write speech synthesis error message.");
            }
        }
    }

    /// <summary>
    /// Finds the session a message goes into, also when the request of the connection is over.
    /// </summary>
    /// <remarks>
    /// A message waits for the answer before it. Its page can go away meanwhile, and <see cref="IAIChatSessionManager.FindAsync"/>
    /// asks the request who the caller is, so it finds nothing then: the message would be lost, or start a chat of its
    /// own. The base remembered the caller before the wait, so the session is read without the request and checked
    /// against that.
    /// </remarks>
    protected override async Task<(AIChatSession ChatSession, bool IsNewSession)> GetOrCreateSessionAsync(
        IServiceProvider services,
        string sessionId,
        AIProfile profile,
        string userPrompt)
    {
        var chatSession = await FindSessionAfterTheRequestEndedAsync(services, sessionId, profile);

        if (chatSession is not null)
        {
            return (chatSession, false);
        }

        return await base.GetOrCreateSessionAsync(services, sessionId, profile, userPrompt);
    }

    /// <summary>
    /// Finds the caller's session of a profile when the request of the connection is over.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="sessionId">The session id.</param>
    /// <param name="profile">The profile the message is for.</param>
    /// <returns>
    /// The session, or <see langword="null"/> when the request can still be read, or the session is not the caller's
    /// or not one of the profile.
    /// </returns>
    internal async Task<AIChatSession> FindSessionAfterTheRequestEndedAsync(IServiceProvider services, string sessionId, AIProfile profile)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || services.GetService<IHttpContextAccessor>()?.HttpContext is not null)
        {
            return null;
        }

        var chatSession = await services.GetRequiredService<IAIChatSessionManager>().FindByIdAsync(sessionId);

        if (chatSession is null || chatSession.ProfileId != profile.ItemId)
        {
            return null;
        }

        // The owner is checked against the user of the connection, or the visitor the base remembered.
        return await AuthorizeSessionAsync(services, chatSession)
            ? chatSession
            : null;
    }

    protected override string GenerateId()
        => IdGenerator.GenerateId();

    protected override string DefaultBlankSessionTitle
        => AIConstants.DefaultBlankSessionTitle;

    protected override async Task<DefaultAIDeploymentSettings> GetDeploymentSettingsAsync(IServiceProvider services)
    {
        var siteService = services.GetRequiredService<ISiteService>();
        var site = await siteService.GetSiteSettingsAsync();

        return site.GetOrCreate<DefaultAIDeploymentSettings>();
    }

    protected override string GetRequiredFieldMessage(string fieldName)
        => S["{0} is required.", fieldName].Value;

    protected override string GetProfileNotFoundMessage()
        => S["Profile not found."].Value;

    protected override string GetSessionNotFoundMessage()
        => S["Session not found."].Value;

    protected override string GetNotAuthorizedMessage()
        => _isSignInCurrent
            ? S["You are not authorized to interact with the given profile."].Value
            : S["Your account has changed since you signed in. Sign in again to go on with this chat."].Value;

    /// <summary>
    /// Gets the message shown when a caller is throttled while starting a new chat session.
    /// </summary>
    /// <param name="result">The rate-limit result.</param>
    /// <remarks>
    /// The message deliberately discloses neither the configured limit, the current count, nor the
    /// retry delay: those values let an abuser tune their traffic to sit just under the throttle. It
    /// still tells a legitimate visitor what happened and that waiting resolves it.
    /// </remarks>
    protected override string GetSessionStartRateLimitMessage(RateLimitResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return S["You've reached the limit for starting new chats. Please wait a few minutes and try again."].Value;
    }

    protected override string GetFriendlyErrorMessage(Exception ex)
        => AIHubErrorMessageHelper.GetFriendlyErrorMessage(ex, S).Value;

    protected override string GetOnlyChatProfilesMessage()
        => S["Only chat profiles can start chat sessions."].Value;

    protected override string GetConversationNotEnabledMessage()
        => S["Conversation mode is not enabled for this profile."].Value;

    protected override string GetNoSttDeploymentMessage()
        => S["No speech-to-text deployment is configured."].Value;

    protected override string GetNoTtsDeploymentMessage()
        => S["No text-to-speech deployment is configured."].Value;

    protected override string GetSttDeploymentNotFoundMessage()
        => S["The configured speech-to-text deployment was not found."].Value;

    protected override string GetTtsDeploymentNotFoundMessage()
        => S["The configured text-to-speech deployment was not found."].Value;

    protected override string GetTtsNotEnabledMessage()
        => S["Text-to-speech is not enabled for this profile."].Value;

    protected override string GetSpeechTextTooLongMessage()
        => S["This message is too long to read aloud."].Value;

    protected override string GetConversationErrorMessage()
        => S["An error occurred during the conversation. Please try again."].Value;

    protected override string GetNotificationActionErrorMessage()
        => S["An error occurred while processing your action. Please try again."].Value;

    protected override string GetTranscriptionErrorMessage(Exception ex = null)
        => S["An error occurred while transcribing the audio. Please try again."].Value;

    protected override string GetSpeechSynthesisErrorMessage(Exception ex = null)
        => S["An error occurred while synthesizing speech. Please try again."].Value;

    protected override void CollectStreamingReferences(
        IServiceProvider services,
        ChatResponseHandlerContext handlerContext,
        Dictionary<string, AICompletionReference> references,
        HashSet<string> contentItemIds)
    {
        var citationCollector = services.GetRequiredService<CitationReferenceCollector>();

        // Collect preemptive RAG references if the handler produced an OrchestrationContext.
        if (handlerContext.Properties.TryGetValue("OrchestrationContext", out var ctxObj) && ctxObj is OrchestrationContext orchestratorContext)
        {
            citationCollector.CollectPreemptiveReferences(orchestratorContext, references, contentItemIds);

            // Remove the key after initial collection to avoid re-collecting on subsequent chunks.
            handlerContext.Properties.Remove("OrchestrationContext");
        }

        // Collect tool references added during streaming.
        citationCollector.CollectToolReferences(references, contentItemIds);
    }

    protected override async Task OnMessageRatedAsync(
        IServiceProvider services,
        AIChatSession chatSession,
        IAIChatSessionPromptStore promptStore)
    {
        var eventService = services.GetService<IAIChatSessionEventService>();

        if (eventService is null)
        {
            return;
        }

        var allPrompts = await promptStore.GetPromptsAsync(chatSession.SessionId);
        var ratings = allPrompts
            .Where(p => p.UserRating.HasValue)
            .Select(p => p.UserRating.Value)
            .ToList();

        if (ratings.Count > 0)
        {
            var thumbsUpCount = ratings.Count(r => r);
            var thumbsDownCount = ratings.Count(r => !r);
            await eventService.RecordUserRatingAsync(chatSession.SessionId, thumbsUpCount, thumbsDownCount);
        }
    }

    /// <summary>
    /// Processes a TemplatePrompt profile by rendering a Liquid template and streaming
    /// the AI response. This is OrchardCore-specific because it depends on
    /// <see cref="IAIProfileTextRenderer"/>.
    /// </summary>
    protected override async Task ProcessGeneratedPromptAsync(
        ChannelWriter<CompletionPartialMessage> writer,
        IServiceProvider services,
        AIProfile profile,
        string sessionId,
        AIProfile parentProfile,
        CancellationToken cancellationToken)
    {
        var sessionManager = services.GetRequiredService<IAIChatSessionManager>();
        var promptStore = services.GetRequiredService<IAIChatSessionPromptStore>();
        var textRenderer = services.GetRequiredService<IAIProfileTextRenderer>();
        var completionContextBuilder = services.GetRequiredService<IAICompletionContextBuilder>();
        var completionService = services.GetRequiredService<IAICompletionService>();
        AIChatSession chatSession;

        // This override replaces the base implementation entirely, so it has to repeat the base
        // class's session-start error handling. A throttled session start is signalled distinctly
        // from a generic error so the client can show it without its clear-and-retry recovery.
        try
        {
            (chatSession, _) = await GetOrCreateSessionAsync(services, sessionId, parentProfile, userPrompt: profile.Name);
        }
        catch (ChatSessionStartRateLimitedException ex)
        {
            await Clients.Caller.ReceiveSessionStartRejected(ex.Message);

            return;
        }
        catch (InvalidOperationException ex)
        {
            await Clients.Caller.ReceiveError(ex.Message);

            return;
        }

        // On the AG-UI protocol the run is started on the session, and the text is written as one message's content,
        // as the base method does: the turn's writer sends every write after the first under one message id as
        // "message replaced", which showed only the last chunk.
        var aguiTurn = writer as AGUIChatTurn;

        if (aguiTurn is not null)
        {
            aguiTurn.Events.ThreadId = chatSession.SessionId;
            await aguiTurn.Events.StartAsync(CancellationToken.None);
        }

        var generatedPrompt = await textRenderer.RenderAsync(profile.PromptTemplate, new Dictionary<string, object>
        {
            ["Profile"] = profile,
            ["Session"] = chatSession,
        });

        if (string.IsNullOrWhiteSpace(generatedPrompt))
        {
            await Clients.Caller.ReceiveError(S["The prompt of this profile could not be prepared. Its template may be invalid or use a filter that isn't available."].Value);

            return;
        }

        var assistantMessage = new AIChatSessionPrompt
        {
            ItemId = GenerateId(),
            SessionId = chatSession.SessionId,
            Role = ChatRole.Assistant,
            IsGeneratedPrompt = true,
            Title = profile.PromptSubject,
        };

        // The template prompt's own usage, not the usage of the profile whose chat shows its answer.
        using var agentScope = AIAgentUsageScope.Begin(profile);
        var completionContext = await completionContextBuilder.BuildAsync(profile, cancellationToken: cancellationToken);

        var deploymentManager = services.GetRequiredService<IAIDeploymentManager>();
        var chatDeployment = await deploymentManager.ResolveSlotAsync(AIDeploymentSlotNames.Chat, deploymentName: completionContext.ChatDeploymentName, cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Unable to resolve a chat deployment for the profile.");

        using var builder = ZString.CreateStringBuilder();
        var references = new Dictionary<string, AICompletionReference>();

        // The session is saved, and the commit releases the YesSql connection, before the model runs. A turn waits on
        // the model for seconds, or for minutes when the provider throttles, and a connection held for that time drains
        // the pool for every other request. The session manager saves the session read before the commit onto the
        // stored one, so the save after the answer updates it instead of adding a second one.
        await SaveChatSessionAsync(services, sessionManager, chatSession);

        await foreach (var chunk in completionService.CompleteStreamingAsync(chatDeployment, [new ChatMessage(ChatRole.User, generatedPrompt)], completionContext, cancellationToken))
        {
            if (string.IsNullOrEmpty(chunk.Text))
            {
                continue;
            }

            builder.Append(chunk.Text);

            if (aguiTurn is not null)
            {
                await aguiTurn.Events.WriteTextAsync(assistantMessage.ItemId, chunk.Text, cancellationToken);

                continue;
            }

            var partialMessage = new CompletionPartialMessage
            {
                SessionId = chatSession.SessionId,
                MessageId = assistantMessage.ItemId,
                Content = chunk.Text,
                References = references,
            };

            await writer.WriteAsync(partialMessage, cancellationToken);
        }

        assistantMessage.Content = builder.ToString();
        assistantMessage.References = references;

        // The answer has streamed, so a Stop click from here on must not lose it.
        await promptStore.CreateAsync(assistantMessage, CancellationToken.None);
        await SaveChatSessionAsync(services, sessionManager, chatSession);
    }
}
