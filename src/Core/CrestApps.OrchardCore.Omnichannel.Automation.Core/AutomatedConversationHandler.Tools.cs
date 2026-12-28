using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Omnichannel.Core.Services;

namespace CrestApps.OrchardCore.Omnichannel.Automation;

public sealed partial class AutomatedConversationHandler
{
    // Builds the request of one automated reply, inside the scopes the caller opened (the conversation, the visitor and
    // the invocation): a scope opened here would end when this method returns. Anyone can write to the address, so the
    // customer's message is untrusted input: like a text message, the reply is offered only the profile's tools the access
    // gate offers a visitor (marked safe for anonymous callers, whose permission the Anonymous role holds, or whose policy
    // decides for visitors), plus the transfer tool when a person is available.
    private async Task<AICompletionContext> BuildReplyContextAsync(
        AutomatedConversationTurn turn,
        AIInvocationContext invocation,
        bool handoffAvailable,
        CancellationToken cancellationToken)
    {
        invocation.ToolExecutionContext = new AIToolExecutionContext(turn.Profile);
        invocation.ChatSession = turn.ChatSession;

        var context = await _completionContextBuilder.BuildAsync(turn.Profile, cancellationToken: cancellationToken);
        context.AdditionalProperties["Session"] = turn.ChatSession;
        invocation.CompletionContext = context;

        await AIConversationTools.AttachForVisitorAsync(
            _toolRegistry,
            _accessGate,
            context,
            handoffAvailable
                ? [AIConversationTools.SystemTool(_toolDefinitions, OmnichannelHandoffHelper.TransferToAgentToolName, "Transfers the current conversation to a live human agent.")]
                : [],
            cancellationToken);

        return context;
    }
}
