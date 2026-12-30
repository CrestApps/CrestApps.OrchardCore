using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Orchestration;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Reads what the person wrote in the chat a tool runs in. An agent only knows the job it was handed, and what was left out of
/// that is lost without anyone noticing. The chat still has it, for the agents of its turn too.
/// </summary>
internal static class ChatUserWords
{
    private const int MaxMessages = 30;

    private const int MaxMessageLength = 20_000;

    /// <summary>
    /// Reads the messages of the person, the last one first.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The messages, or none when the tool runs outside a chat.</returns>
    public static async Task<IReadOnlyList<string>> ReadAsync(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        IEnumerable<string> messages = [];
        var scope = AIInvocationScope.Current;

        if (scope?.ChatSession?.SessionId is { Length: > 0 } sessionId && services.GetService<IAIChatSessionPromptStore>() is { } sessionPrompts)
        {
            messages = (await sessionPrompts.GetPromptsAsync(sessionId))
                .Where(prompt => prompt.Role == ChatRole.User && !prompt.IsGeneratedPrompt)
                .Select(prompt => prompt.Content);
        }
        else if (scope?.ChatInteraction?.ItemId is { Length: > 0 } interactionId && services.GetService<IChatInteractionPromptStore>() is { } interactionPrompts)
        {
            messages = (await interactionPrompts.GetPromptsAsync(interactionId))
                .Where(prompt => prompt.Role == ChatRole.User && !prompt.IsGeneratedPrompt)
                .Select(prompt => prompt.Text);
        }

        return messages
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .Reverse()
            .Take(MaxMessages)
            .Select(message => message.Length > MaxMessageLength ? message[..MaxMessageLength] : message)
            .ToArray();
    }
}
