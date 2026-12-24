using CrestApps.Core;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Core.Liquid;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Renders the instructions an author wrote as a Liquid template with the conversation's values, so a profile's
/// instructions can say <c>{{ Variables.first_name }}</c> or <c>{{ Contact.DisplayText }}</c> on every channel.
/// </summary>
/// <remarks>
/// Only the author's own text in the composed system message is rendered. Prompt templates and persona instructions are
/// already rendered by CrestApps.Core, and what other handlers add, such as the note about a customer, is not a template:
/// braces in it stay as written. Instructions without Liquid markup are left alone, and instructions that can't be
/// rendered are used as written rather than failing the conversation.
/// </remarks>
public sealed class AIConversationLiquidCompletionContextBuilderHandler : IAICompletionContextBuilderHandler
{
    private readonly IAIProfileTextRenderer _renderer;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIConversationLiquidCompletionContextBuilderHandler"/> class.
    /// </summary>
    /// <param name="renderer">Renders what the author wrote.</param>
    public AIConversationLiquidCompletionContextBuilderHandler(IAIProfileTextRenderer renderer)
    {
        _renderer = renderer;
    }

    /// <inheritdoc/>
    public Task BuildingAsync(AICompletionContextBuildingContext context)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task BuiltAsync(AICompletionContextBuiltContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var instructions = GetInstructions(context.Resource);
        var systemMessage = context.Context.SystemMessage;

        if (string.IsNullOrEmpty(systemMessage) || !RestrictedLiquid.HasLiquid(instructions))
        {
            return;
        }

        // Not there when the caller replaced the system message with its own.
        var start = systemMessage.IndexOf(instructions, StringComparison.Ordinal);

        if (start < 0 || await _renderer.RenderAsync(instructions, BuildModels(AIConversationScope.Resolve(), context.Resource)) is not { } rendered)
        {
            return;
        }

        context.Context.SystemMessage = string.Concat(systemMessage.AsSpan(0, start), rendered, systemMessage.AsSpan(start + instructions.Length));
    }

    /// <summary>
    /// Builds the values the instructions can read.
    /// </summary>
    /// <param name="conversation">The current conversation, or <see langword="null"/> outside one.</param>
    /// <param name="resource">The profile or interaction the request is built for.</param>
    /// <returns>The template values by name.</returns>
    public static Dictionary<string, object> BuildModels(AIConversationContext conversation, object resource)
    {
        var models = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
        {
            ["Variables"] = conversation?.GetVariables() ?? new Dictionary<string, string>(),
        };

        if (resource is AIProfile profile)
        {
            models["Profile"] = profile;
        }

        if (conversation is null)
        {
            return models;
        }

        models["Conversation"] = new AIConversationTemplateModel(conversation);

        if (conversation.Session is not null)
        {
            models["Session"] = conversation.Session;
        }

        if (conversation.Contact is not null)
        {
            models["Contact"] = conversation.Contact;
        }

        foreach (var (name, value) in conversation.Values)
        {
            if (value is not null)
            {
                models.TryAdd(name, value);
            }
        }

        return models;
    }

    private static string GetInstructions(object resource)
        => resource switch
        {
            AIProfile profile when profile.TryGet<AIProfileMetadata>(out var metadata) => metadata.SystemMessage,
            ChatInteraction interaction => interaction.SystemMessage,
            _ => null,
        };
}
