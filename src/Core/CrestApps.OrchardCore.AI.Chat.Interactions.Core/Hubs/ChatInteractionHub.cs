using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat.Hubs;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.ResponseHandling;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Chat.Interactions.Core;
using CrestApps.OrchardCore.AI.Chat.Interactions.Settings;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Chat.Interactions.Hubs;

/// <summary>
/// OrchardCore-specific chat interaction hub. Inherits all behavior from
/// <see cref="ChatInteractionHubBase"/> and overrides hooks to integrate with
/// OrchardCore's scoping, authorization, localization, analytics, and citation systems.
/// </summary>
[Authorize]
[NotUserActivity]
public sealed class ChatInteractionHub : ChatInteractionHubBase
{
    private readonly IStringLocalizer S;

    // Set while SaveSettings runs: the selection the interaction had before any settings handler ran, read when the
    // interaction is authorized, which is the last step before the handlers.
    private bool _isSavingSettings;

    // Whether the last check found the sign-in still valid. A hub object serves one call, so it is that call's answer.
    private bool _isSignInCurrent = true;
    private ChatInteractionSelection _savedSelection;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatInteractionHub"/> class.
    /// </summary>
    /// <param name="services">The service provider for resolving dependencies.</param>
    /// <param name="clock">The clock for obtaining the current UTC time.</param>
    /// <param name="logger">The logger instance.</param>
    /// <param name="stringLocalizer">The string localizer for this hub.</param>
    public ChatInteractionHub(
        IServiceProvider services,
        TimeProvider timeProvider,
        ILogger<ChatInteractionHub> logger,
        IStringLocalizer<ChatInteractionHub> stringLocalizer)
        : base(services, timeProvider, logger)
    {
        S = stringLocalizer;
    }

    protected override Task ExecuteInScopeAsync(Func<IServiceProvider, Task> action)
        => ShellScope.UsingChildScopeAsync(scope => action(scope.ServiceProvider));

    public override async Task SaveSettings(string itemId, JsonElement settings)
    {
        _isSavingSettings = true;

        try
        {
            await base.SaveSettings(itemId, settings);
        }
        finally
        {
            _isSavingSettings = false;
            _savedSelection = null;
        }
    }

    protected override async Task<bool> AuthorizeAsync(IServiceProvider services, ChatInteraction interaction)
    {
        if (_isSavingSettings && _savedSelection is null && interaction is not null)
        {
            _savedSelection = ChatInteractionSelection.From(interaction);
        }

        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        // The caller is the one of the connection. Its HttpContext is not read here: a turn can outlive the request, and
        // reading a request that ended throws.
        var user = Context.User;

        // The connection keeps the user from when it opened. The check goes on when the connection has ended, as the turn does.
        _isSignInCurrent = await services.GetRequiredService<IAIUserSignInCheck>().IsCurrentAsync(user, CancellationToken.None);

        return _isSignInCurrent && await authorizationService.AuthorizeAsync(user, AIPermissions.EditChatInteractions, interaction);
    }

    protected override string GenerateId()
        => IdGenerator.GenerateId();

    protected override async Task<DefaultAIDeploymentSettings> GetDeploymentSettingsAsync(IServiceProvider services)
    {
        var siteService = services.GetRequiredService<ISiteService>();
        var site = await siteService.GetSiteSettingsAsync();

        return site.GetOrCreate<DefaultAIDeploymentSettings>();
    }

    protected override async Task<ChatMode> GetChatModeAsync(IServiceProvider services)
    {
        var siteService = services.GetRequiredService<ISiteService>();
        var site = await siteService.GetSiteSettingsAsync();

        return site.GetOrCreate<ChatInteractionChatModeSettings>().ChatMode;
    }

    protected override async Task<bool> IsTextToSpeechPlaybackEnabledAsync(IServiceProvider services)
    {
        var siteService = services.GetRequiredService<ISiteService>();
        var site = await siteService.GetSiteSettingsAsync();

        return site.GetOrCreate<ChatInteractionChatModeSettings>().EnableTextToSpeechPlayback;
    }

    protected override string GetRequiredFieldMessage(string fieldName)
        => S["{0} is required.", fieldName].Value;

    protected override string GetInteractionNotFoundMessage()
        => S["Interaction not found."].Value;

    protected override string GetNotAuthorizedMessage()
        => _isSignInCurrent
            ? S["You are not authorized to access chat interactions."].Value
            : S["Your account has changed since you signed in. Sign in again to go on with this chat."].Value;

    protected override string GetFriendlyErrorMessage(Exception ex)
        => AIHubErrorMessageHelper.GetFriendlyErrorMessage(ex, S).Value;

    protected override string GetConversationNotEnabledMessage()
        => S["Conversation mode is not enabled for chat interactions."].Value;

    protected override string GetNoSttDeploymentMessage()
        => S["No speech-to-text deployment is configured or available."].Value;

    protected override string GetNoTtsDeploymentMessage()
        => S["No text-to-speech deployment is configured or available."].Value;

    protected override string GetTtsNotEnabledMessage()
        => S["Text-to-speech is not enabled for chat interactions."].Value;

    protected override string GetConversationErrorMessage()
        => S["An error occurred during the conversation. Please try again."].Value;

    protected override string GetNotificationActionErrorMessage()
        => S["An error occurred while processing your action. Please try again."].Value;

    protected override string GetTranscriptionErrorMessage(Exception ex = null)
        => S["An error occurred while transcribing the audio. Please try again."].Value;

    protected override string GetSpeechSynthesisErrorMessage(Exception ex = null)
        => S["An error occurred while synthesizing speech. Please try again."].Value;

    protected override string GetSpeechTextTooLongMessage()
        => S["This message is too long to read aloud."].Value;

    protected override string GetSettingsValidationMessage(string propertyName) => propertyName switch
    {
        "strictness" => S["Strictness must be between 1 and 5."].Value,
        "topNDocuments" => S["Retrieved documents must be between 3 and 20."].Value,
        "temperature" => S["Temperature must be between 0 and 2."].Value,
        "topP" => S["Top P must be between 0 and 1."].Value,
        "frequencyPenalty" => S["Frequency penalty must be between 0 and 2."].Value,
        "presencePenalty" => S["Presence penalty must be between 0 and 2."].Value,
        "pastMessagesCount" => S["Past messages must be between 2 and 50."].Value,
        "maxTokens" => S["Max response tokens must be 4 or greater."].Value,
        "documentRetrievalMode" => S["Document retrieval mode is invalid."].Value,
        "filter" => S["Invalid filter value. It must be a valid OData filter."].Value,
        _ => S["One or more settings are invalid."].Value,
    };

    protected override void CollectStreamingReferences(
        IServiceProvider services,
        ChatResponseHandlerContext handlerContext,
        Dictionary<string, AICompletionReference> references,
        HashSet<string> contentItemIds)
    {
        var citationCollector = services.GetRequiredService<CitationReferenceCollector>();

        if (handlerContext.Properties.TryGetValue("OrchestrationContext", out var ctxObj) && ctxObj is OrchestrationContext orchestratorContext)
        {
            citationCollector.CollectPreemptiveReferences(orchestratorContext, references, contentItemIds);
            handlerContext.Properties.Remove("OrchestrationContext");
        }

        citationCollector.CollectToolReferences(references, contentItemIds);
    }

    protected override Task OnAssistantPromptCreatedAsync(
        IServiceProvider services,
        ChatInteractionPrompt prompt,
        HashSet<string> contentItemIds)
    {
        if (contentItemIds.Count > 0)
        {
            prompt.Put(new ChatInteractionPromptContentMetadata
            {
                ContentItemIds = contentItemIds.ToList(),
            });
        }

        return Task.CompletedTask;
    }

    protected override object CreateInteractionPayload(
        ChatInteraction interaction,
        IReadOnlyCollection<ChatInteractionPrompt> prompts)
    {
        return new
        {
            interaction.ItemId,
            interaction.Title,
            interaction.ConnectionName,
            DeploymentId = interaction.ChatDeploymentName,
            // The part of an answer before a message that joined it can have only called tools: it has nothing to show.
            Messages = prompts
                .Where(message => message.Role != ChatRole.Assistant || message.IsStopped || !string.IsNullOrEmpty(message.Text))
                .Select(message => new AIChatResponseMessageDetailed
                {
                    Id = message.ItemId,
                    Role = message.Role.Value,
                    IsGeneratedPrompt = message.IsGeneratedPrompt,
                    IsStopped = message.IsStopped,
                    Title = message.Title,
                    Content = message.Text,
                    References = message.References,
                    Appearance = message.GetOrCreate<AssistantMessageAppearance>(),
                }),
        };
    }

    protected override async Task ApplyCoreSettingsAsync(IServiceProvider services, ChatInteraction interaction, JsonElement settings)
    {
        // The selection saved before the settings handlers ran, so a handler that changes it cannot widen what is kept.
        var savedSelection = _savedSelection ?? ChatInteractionSelection.From(interaction);

        await base.ApplyCoreSettingsAsync(services, interaction, settings);

        await ApplySelectionAsync(services, Context?.User, interaction, savedSelection, settings, Context?.ConnectionAborted ?? CancellationToken.None);

        // The chat interaction saves its editor through this hub (there is no form POST), so the
        // metadata-driven model parameters are collected as namespaced "setting-input" values and persisted
        // here onto AIDeploymentParametersMetadata: the chat deployment selection in Values and the utility
        // deployment selection in UtilityValues, both of which the framework applies at runtime.
        interaction.Put(new AIDeploymentParametersMetadata
        {
            Values = ExtractModelParameters(settings, ChatInteractionModelParameterSettingKeys.ChatDeployment),
            UtilityValues = ExtractModelParameters(settings, ChatInteractionModelParameterSettingKeys.UtilityDeployment),
        });
    }

    /// <summary>
    /// Applies the posted tools, agents and MCP and A2A connections to the ones saved before, by the rule every picker
    /// follows (<see cref="AIToolPickerSelection"/>): the post replaces the saved selection only for what the user may
    /// pick, and anything else keeps its saved state, kept if saved and never added. So a lower user's save keeps what
    /// someone with more access chose, and an id the user made up is not added.
    /// </summary>
    /// <remarks>
    /// The base hub applies the same rule; this applies it again with Orchard Core's stricter agent check: an agent is
    /// pickable only when it is user-selectable and its own rule offers it to the user, or the user holds
    /// <see cref="AIPermissions.AccessAnyAIAgent"/> (see <see cref="AIAgentPicking"/>). Tools
    /// are pickable as the registered <see cref="IAIToolAccessEvaluator"/> decides, and connections as the registered
    /// <see cref="IAIConnectionSelectionFilter"/> chain does.
    /// </remarks>
    /// <param name="services">The services.</param>
    /// <param name="user">The user saving the interaction.</param>
    /// <param name="interaction">The interaction being saved.</param>
    /// <param name="saved">The selection saved before the save.</param>
    /// <param name="settings">The posted settings.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal static async Task ApplySelectionAsync(
        IServiceProvider services,
        ClaimsPrincipal user,
        ChatInteraction interaction,
        ChatInteractionSelection saved,
        JsonElement settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(interaction);
        ArgumentNullException.ThrowIfNull(saved);

        interaction.ToolNames = [.. await AIToolPickerSelection.ApplyToolNamesAsync(
            services.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value,
            services.GetService<IAIToolAccessEvaluator>(),
            user,
            saved.ToolNames,
            JsonHelper.GetStringArray(settings, "toolNames"),
            services.GetService<ILogger<ChatInteractionHub>>(),
            cancellationToken)];

        interaction.AgentNames = [.. await ApplyAgentNamesAsync(
            services,
            user,
            saved.AgentNames,
            JsonHelper.GetStringArray(settings, "agentNames"),
            cancellationToken)];

        var connectionFilters = services.GetServices<IAIConnectionSelectionFilter>();

        interaction.McpConnectionIds = [.. await AIToolPickerSelection.ApplyConnectionIdsAsync(
            connectionFilters,
            AIConnectionSelectionTypes.Mcp,
            saved.McpConnectionIds,
            JsonHelper.GetStringArray(settings, "mcpConnectionIds"),
            cancellationToken)];

        interaction.A2AConnectionIds = [.. await AIToolPickerSelection.ApplyConnectionIdsAsync(
            connectionFilters,
            AIConnectionSelectionTypes.A2A,
            saved.A2AConnectionIds,
            JsonHelper.GetStringArray(settings, "a2aConnectionIds"),
            cancellationToken)];
    }

    /// <summary>
    /// Applies the posted agents to the saved ones: the user adds or removes only the user-selectable agents they may use,
    /// and the others keep their saved state.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="user">The user saving the interaction.</param>
    /// <param name="saved">The saved agent names.</param>
    /// <param name="posted">The posted agent names.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The agent names to save.</returns>
    internal static async Task<string[]> ApplyAgentNamesAsync(
        IServiceProvider services,
        ClaimsPrincipal user,
        IEnumerable<string> saved,
        IEnumerable<string> posted,
        CancellationToken cancellationToken = default)
    {
        var agents = (await services.GetRequiredService<IAIProfileManager>().GetAsync(AIProfileType.Agent, cancellationToken) ?? [])
            .Where(agent => agent.IsUserSelectableAgent() && !string.IsNullOrWhiteSpace(agent.Name))
            .DistinctBy(agent => agent.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var usable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var agent in agents)
        {
            // The agent's own rule must let the user in, as the tool registry checks when it offers the agent.
            if (await AIAgentPicking.MayPickAsync(services, user, agent, cancellationToken))
            {
                usable.Add(agent.Name);
            }
        }

        return AIToolPickerSelection.Apply(saved, posted, usable.Contains, StringComparer.OrdinalIgnoreCase);
    }

    private static Dictionary<string, string> ExtractModelParameters(JsonElement settings, string prefix)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (settings.ValueKind != JsonValueKind.Object)
        {
            return values;
        }

        var keyPrefix = prefix + ":";

        foreach (var property in settings.EnumerateObject())
        {
            if (!property.Name.StartsWith(keyPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            var name = property.Name[keyPrefix.Length..];

            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            var value = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number => property.Value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => null,
            };

            if (!string.IsNullOrWhiteSpace(value))
            {
                values[name] = value.Trim();
            }
        }

        return values;
    }

    /// <summary>
    /// The tools, agents and connections an interaction had saved before a save changed them.
    /// </summary>
    /// <param name="ToolNames">The saved tool names.</param>
    /// <param name="AgentNames">The saved agent names.</param>
    /// <param name="McpConnectionIds">The saved MCP connection ids.</param>
    /// <param name="A2AConnectionIds">The saved A2A connection ids.</param>
    internal sealed record ChatInteractionSelection(
        string[] ToolNames,
        string[] AgentNames,
        string[] McpConnectionIds,
        string[] A2AConnectionIds)
    {
        /// <summary>
        /// Reads the selection of an interaction.
        /// </summary>
        /// <param name="interaction">The interaction.</param>
        /// <returns>A copy of its selection.</returns>
        public static ChatInteractionSelection From(ChatInteraction interaction)
        {
            ArgumentNullException.ThrowIfNull(interaction);

            return new(
                interaction.ToolNames?.ToArray() ?? [],
                interaction.AgentNames?.ToArray() ?? [],
                interaction.McpConnectionIds?.ToArray() ?? [],
                interaction.A2AConnectionIds?.ToArray() ?? []);
        }
    }
}
