using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Omnichannel.Core.Services;

namespace CrestApps.OrchardCore.Omnichannel.Automation;

public sealed partial class AutomatedConversationHandler
{
    // Builds the request of one automated reply. The conversation it belongs to stays current, and the tools run for the
    // customer who wrote, until the returned scope is disposed, whatever started this reply. Anyone can write to the
    // address, so the customer's message is untrusted input: like a text message, the reply is offered only the profile's
    // tools the access gate offers a visitor (marked safe for anonymous callers, whose permission the Anonymous role
    // holds, or whose policy decides for visitors), plus the transfer tool when a person is available.
    private async Task<(AICompletionContext Context, IDisposable Scope)> BuildReplyContextAsync(
        AutomatedConversationTurn turn,
        bool handoffAvailable,
        CancellationToken cancellationToken)
    {
        var conversationContext = _conversationContextFactory is null || turn.Activity is null
            ? null
            : await _conversationContextFactory.CreateAsync(turn.Activity, turn.ChatSession, turn.Profile, cancellationToken);
        var scope = new ReplyScope();

        if (conversationContext is not null)
        {
            scope.Push(AIConversationScope.Begin(conversationContext));
        }

        try
        {
            _userAccessor?.SetVisitor();

            var invocationScope = AIInvocationScope.Begin();
            scope.Push(invocationScope);
            invocationScope.Context.ToolExecutionContext = new AIToolExecutionContext(turn.Profile);
            invocationScope.Context.ChatSession = turn.ChatSession;

            var context = await _completionContextBuilder.BuildAsync(turn.Profile, cancellationToken: cancellationToken);
            context.AdditionalProperties["Session"] = turn.ChatSession;
            invocationScope.Context.CompletionContext = context;

            await AIConversationTools.AttachForVisitorAsync(
                _toolRegistry,
                _accessGate,
                context,
                handoffAvailable
                    ? [AIConversationTools.SystemTool(_toolDefinitions, OmnichannelHandoffHelper.TransferToAgentToolName, "Transfers the current conversation to a live human agent.")]
                    : [],
                cancellationToken);

            return (context, scope);
        }
        catch
        {
            scope.Dispose();

            throw;
        }
    }

    // Ends the scopes in the reverse order they began: the invocation scope, then the conversation scope.
    private sealed class ReplyScope : IDisposable
    {
        private readonly Stack<IDisposable> _scopes = new();

        public void Push(IDisposable scope)
            => _scopes.Push(scope);

        public void Dispose()
        {
            while (_scopes.TryPop(out var scope))
            {
                scope.Dispose();
            }
        }
    }
}
