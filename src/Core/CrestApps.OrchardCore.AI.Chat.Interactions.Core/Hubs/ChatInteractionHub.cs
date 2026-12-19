using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat.Hubs;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.ResponseHandling;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Chat.Interactions.Core;
using CrestApps.OrchardCore.AI.Chat.Interactions.Settings;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Chat.Interactions.Hubs;

/// <summary>
/// OrchardCore-specific chat interaction hub. Inherits all behavior from
/// <see cref="ChatInteractionHubBase"/> and overrides hooks to integrate with
/// OrchardCore's scoping, authorization, localization, analytics, and citation systems.
/// </summary>
[Authorize]
public sealed class ChatInteractionHub : ChatInteractionHubBase
{
    private readonly IStringLocalizer S;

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

    protected override async Task<bool> AuthorizeAsync(IServiceProvider services, ChatInteraction interaction)
    {
        var authorizationService = services.GetRequiredService<IAuthorizationService>();
        var httpContext = Context.GetHttpContext();

        return await authorizationService.AuthorizeAsync(httpContext.User, AIPermissions.EditChatInteractions, interaction);
    }

    protected override DateTime GetUtcNow()
    {
        var clock = Context.GetHttpContext()?.RequestServices?.GetService<IClock>();
        return clock?.UtcNow ?? base.GetUtcNow();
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
        => S["You are not authorized to access chat interactions."].Value;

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
            Messages = prompts.Select(message => new AIChatResponseMessageDetailed
            {
                Id = message.ItemId,
                Role = message.Role.Value,
                IsGeneratedPrompt = message.IsGeneratedPrompt,
                Title = message.Title,
                Content = message.Text,
                References = message.References,
                Appearance = message.GetOrCreate<AssistantMessageAppearance>(),
            }),
        };
    }

    protected override async Task ApplyCoreSettingsAsync(IServiceProvider services, ChatInteraction interaction, JsonElement settings)
    {
        var savedToolNames = interaction.ToolNames?.ToArray() ?? [];
        var savedAgentNames = interaction.AgentNames?.ToArray() ?? [];

        await base.ApplyCoreSettingsAsync(services, interaction, settings);

        // A user changes only the tools they may pick: a tampered payload adds nothing, and the tools someone with more
        // access chose stay. A tool that can't be picked at all, such as the tool of a feature that is off, is never posted
        // by the editor and stays too.
        var toolDefinitions = services.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;
        var pickableTools = await services.GetRequiredService<IAIToolAccessEvaluator>()
            .GetPickableToolsAsync(Context.User, toolDefinitions);

        interaction.ToolNames = [.. AIToolPickerSelection.MergeTools(
            interaction.ToolNames,
            savedToolNames,
            pickableTools.Keys,
            toolDefinitions,
            mayRemoveUnavailable: false)];

        // Agents follow the same rule: the user adds or removes only the agents they may use, and the ones someone with
        // more access chose stay.
        interaction.AgentNames = [.. await MergeAgentsAsync(services, Context.User, interaction.AgentNames, savedAgentNames)];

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
    /// Merges the agents a user posted with the saved ones: a user adds or removes only agents they may use, and the
    /// ones someone with more access chose stay.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="user">The user saving the interaction.</param>
    /// <param name="posted">The posted agent names.</param>
    /// <param name="saved">The saved agent names.</param>
    /// <returns>The agent names to save.</returns>
    internal static async Task<string[]> MergeAgentsAsync(IServiceProvider services, ClaimsPrincipal user, IEnumerable<string> posted, IEnumerable<string> saved)
    {
        var agents = (await services.GetRequiredService<IAIProfileManager>().GetAsync(AIProfileType.Agent) ?? [])
            .Where(agent => agent.IsUserSelectableAgent() && !string.IsNullOrWhiteSpace(agent.Name))
            .Select(agent => agent.Name)
            .ToArray();

        var authorizationService = services.GetRequiredService<IAuthorizationService>();
        var usable = new List<string>();

        foreach (var agent in agents)
        {
            if (await authorizationService.AuthorizeAsync(user, AIPermissions.AccessAIAgent, (object)agent))
            {
                usable.Add(agent);
            }
        }

        return AIToolPickerSelection.Merge(posted, saved, usable, agents);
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
}
