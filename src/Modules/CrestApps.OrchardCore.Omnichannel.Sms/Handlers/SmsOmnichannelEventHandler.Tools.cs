using System.Collections.Concurrent;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Sms.Services;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Omnichannel.Sms.Handlers;

/// <summary>
/// The tools of an automated SMS reply: which ones the model is offered, and what they did, kept so a reply that is asked
/// for again does not run them twice.
/// </summary>
internal sealed partial class SmsOmnichannelEventHandler
{
    // Offers the model the tools of a reply, and records each one that runs in toolRuns.
    private async Task AttachReplyToolsAsync(
        AICompletionContext context,
        bool handoffAvailable,
        IEnumerable<AIChatSessionPrompt> owedPrompts,
        ConcurrentQueue<AIToolRun> toolRuns,
        CancellationToken cancellationToken)
    {
        // The profile's tools a texter may call, plus the transfer tool when a live agent is available. Anyone can text the
        // number, so only tools marked safe for callers who are not signed in, or whose permission the Anonymous role holds,
        // are offered. The completion service is called directly rather than through the orchestrator, so they must be
        // attached here or the model sees no tools at all.
        await AIConversationTools.AttachForVisitorAsync(
            _toolRegistry,
            _accessGate,
            context,
            handoffAvailable
                ? [AIConversationTools.SystemTool(_toolDefinitions, OmnichannelHandoffHelper.TransferToAgentToolName, "Transfers the current conversation to a live human agent.")]
                : [],
            cancellationToken);

        // What the tools did is kept with the customer's message, because a reply that is never sent is asked for again from
        // a transcript that does not show it. The tools that already ran for this message return what they returned then, so
        // asking again never books a callback twice. A tool that only reads still runs when it is asked something else, such
        // as another order. The transfer tool only records a decision for this turn, so it always runs.
        AIConversationTools.RecordRuns(context, run =>
        {
            if (run.Name != OmnichannelHandoffHelper.TransferToAgentToolName)
            {
                toolRuns.Enqueue(run);
            }
        });
        AIConversationTools.Replay(context, owedPrompts.SelectMany(SmsToolRuns.GetRuns));
    }

    // Asks the model for the reply and keeps what its tools did. The runs are written with the handler's own token, so a
    // newer text that cancels the generation does not lose them.
    private async Task<ChatResponse> CompleteReplyAsync(
        AIDeployment deployment,
        List<ChatMessage> transcript,
        AICompletionContext context,
        AIChatSessionPrompt answeredPrompt,
        ConcurrentQueue<AIToolRun> toolRuns,
        CancellationToken generationToken,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _aICompletionService.CompleteAsync(deployment, transcript, context, generationToken);
        }
        finally
        {
            // Also when the provider failed after a tool ran: that reply is asked for again too. When this cannot be written
            // the turn ends as a failed completion, because the reply could not be recorded either and would be sent twice.
            await RecordToolRunsAsync(answeredPrompt, toolRuns, cancellationToken);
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
}
