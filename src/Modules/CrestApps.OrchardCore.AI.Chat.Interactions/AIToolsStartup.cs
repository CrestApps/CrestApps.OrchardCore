using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Chat.Interactions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Chat.Interactions;

/// <summary>
/// Registers the chat interaction tools when the AI Agent feature is on with AI Chat Interactions: list the caller's
/// own interactions, and delete one with its documents, which asks for approval.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListChatInteractionsTool>(ListChatInteractionsTool.TheName)
            .WithTitle(S["List Chat Interactions"])
            .WithDescription(S["Lists the signed-in user's own chat interactions (ad-hoc chats with documents), newest first, with their documents' names."])
            .WithCategory(S["AI Chat Interactions"])
            .Selectable();

        services.AddCoreAITool<DeleteChatInteractionTool>(DeleteChatInteractionTool.TheName)
            .WithTitle(S["Delete Chat Interaction"])
            .WithDescription(S["Deletes one of the signed-in user's own chat interactions and its documents. It cannot be undone."])
            .WithCategory(S["AI Chat Interactions"])
            .AsDestructive()
            .Selectable();
    }
}
