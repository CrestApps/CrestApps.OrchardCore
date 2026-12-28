using CrestApps.Core;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Chat.Handlers;
using CrestApps.Core.AI.Chat.Services;
using CrestApps.Core.AI.Handlers;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Conversations;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Handlers;

/// <summary>
/// Tells the conversation turn handlers about what a chat's latest answer completed: what the visitor asked and what
/// the AI answered. Phone calls and text threads report their turns as they save them.
/// </summary>
/// <remarks>
/// One complete answer can follow several messages: the visitor can send a message that joins the answer while the AI
/// works on it, and can stop an answer and ask again. A stopped answer runs no session handler, so its messages are
/// reported with the next complete answer. The session remembers the last message that was reported.
/// </remarks>
internal sealed class ConversationTurnChatSessionHandler : AIChatSessionHandlerBase
{
    private readonly IAIConversationTurnNotifier _turnNotifier;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConversationTurnChatSessionHandler"/> class.
    /// </summary>
    /// <param name="turnNotifier">The turn notifier.</param>
    public ConversationTurnChatSessionHandler(IAIConversationTurnNotifier turnNotifier)
    {
        _turnNotifier = turnNotifier;
    }

    /// <inheritdoc/>
    public override async Task MessageCompletedAsync(ChatMessageCompletedContext context, CancellationToken cancellationToken = default)
    {
        var prompts = context.Prompts?
            .Where(prompt => !prompt.IsGeneratedPrompt)
            .OrderBy(prompt => prompt.CreatedUtc)
            .ToList();

        if (prompts is not { Count: > 0 })
        {
            return;
        }

        foreach (var prompt in GetUnreportedTurns(context.ChatSession, prompts))
        {
            var role = prompt.Role == ChatRole.User
                ? AIConversationTurn.CustomerRole
                : AIConversationTurn.AssistantRole;

            await _turnNotifier.NotifyAsync(context.ChatSession, role, prompt.Content, cancellationToken);
        }

        // The hub saves the session after its handlers ran.
        context.ChatSession.Put(new ReportedConversationTurns
        {
            LastPromptId = prompts[^1].ItemId,
        });
    }

    private static List<AIChatSessionPrompt> GetUnreportedTurns(AIChatSession chatSession, List<AIChatSessionPrompt> prompts)
    {
        var spoken = prompts
            .Where(prompt => !string.IsNullOrWhiteSpace(prompt.Content) && (prompt.Role == ChatRole.User || prompt.Role == ChatRole.Assistant))
            .ToList();

        if (chatSession.TryGet<ReportedConversationTurns>(out var reported))
        {
            if (string.IsNullOrEmpty(reported.LastPromptId))
            {
                // The first complete answer of the session: everything from its first message on is new. What comes
                // before that is the profile's initial prompt, which the AI did not say in answer to anything.
                return spoken.SkipWhile(prompt => prompt.Role != ChatRole.User).ToList();
            }

            var lastReportedIndex = prompts.FindIndex(prompt => prompt.ItemId == reported.LastPromptId);

            if (lastReportedIndex >= 0)
            {
                var unreported = prompts.Skip(lastReportedIndex + 1).ToHashSet();

                return spoken.Where(unreported.Contains).ToList();
            }
        }

        // Nothing says what was reported: the session is older than this, or its history was cleared. Then the turn is
        // the last message and its answer, so nothing is reported twice.
        var turn = new List<AIChatSessionPrompt>();
        var question = spoken.LastOrDefault(prompt => prompt.Role == ChatRole.User);

        if (question is not null)
        {
            turn.Add(question);
        }

        if (spoken.Count > 0 && spoken[^1].Role == ChatRole.Assistant)
        {
            turn.Add(spoken[^1]);
        }

        return turn;
    }
}
