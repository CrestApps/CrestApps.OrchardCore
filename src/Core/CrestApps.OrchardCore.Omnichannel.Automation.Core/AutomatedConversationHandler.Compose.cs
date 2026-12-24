using System.Data.Common;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Omnichannel.Automation;

public sealed partial class AutomatedConversationHandler
{
    // Composes one automated reply: the conversation, visitor and invocation scopes are opened here, where the completion
    // runs, because a scope opened in an async helper ends when the helper returns.
    private async Task<string> ComposeAsync(
        AutomatedConversationTurn turn,
        List<ChatMessage> transcript,
        bool handoffAvailable,
        AutomatedTurnOutcome outcome,
        CancellationToken generationToken,
        CancellationToken cancellationToken)
    {
        string reply;

        try
        {
            // The scopes of the reply are opened here, in the method that runs the completion, and not in a helper: each
            // keeps its value in an AsyncLocal, and a value set inside an async method is undone when that method returns.
            // The conversation stays current, and the tools run for the customer who wrote (a visitor, whatever started
            // this reply, even a caller scope around it), until the completion is done.
            var conversationContext = _conversationContextFactory is null || turn.Activity is null
                ? null
                : await _conversationContextFactory.CreateAsync(turn.Activity, turn.ChatSession, turn.Profile, generationToken);
            using IDisposable conversationScope = conversationContext is null ? null : AIConversationScope.Begin(conversationContext);
            using var visitorScope = _userAccessor?.BeginVisitorScope();
            using var invocationScope = AIInvocationScope.Begin();

            // The customer's message is untrusted input, so the reply is offered only the tools a visitor may call.
            var context = await BuildReplyContextAsync(turn, invocationScope.Context, handoffAvailable, generationToken);

            // The subject the customer wrote under says what the conversation is about, on a channel that has one. It is the
            // customer's own words, so it goes in their turn, never in an instruction to the model.
            AutomatedConversationTranscript.PrefixSubject(transcript, turn.ReplyTo?.GetSubject());

            // When a person is available, the transfer tool is offered for this turn, with guidance on when to use it. The
            // guidance is a leading system message, so it never reaches the should-respond judgement.
            if (handoffAvailable)
            {
                var instructions = OmnichannelHandoffHelper.BuildHandoffInstructions(turn.FlowSettings);

                if (!string.IsNullOrEmpty(instructions))
                {
                    transcript.Insert(0, new ChatMessage(ChatRole.System, instructions));
                }
            }

            var deployment = await _deploymentManager.ResolveSlotAsync(AIDeploymentSlotNames.Chat, deploymentName: context.ChatDeploymentName, cancellationToken: generationToken)
                ?? throw new InvalidOperationException($"Unable to resolve a chat deployment for AI profile '{turn.Profile.ItemId}'.");

            _handoffTurn.Reset();

            using var usageScope = AIUsageScope.Begin(contextType: turn.Channel.UsageCategory);
            var completion = await _completionService.CompleteAsync(deployment, transcript, context, generationToken);

            reply = completion.GetAnswerText();
            outcome.HandoffRequested = handoffAvailable && _handoffTurn.HandoffRequested;
            outcome.HandoffReason = outcome.HandoffRequested ? _handoffTurn.Reason : null;
        }
        catch (Exception ex) when (generationToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // A newer message superseded this turn mid-generation. The AI client may wrap the cancellation in its own
            // exception, so the token decides, not the exception type.
            throw new OperationCanceledException("The automated reply was superseded by a newer message.", ex, generationToken);
        }
        catch (Exception ex) when (ex is not DbException)
        {
            // A database failure is not swallowed: it cancels the session, and a recovery pass driving more turns in this
            // scope must stop rather than send replies it can no longer record.
            _logger.LogError(ex, "The AI completion failed for Activity {ActivityId} with AI profile {ProfileId}.", turn.Activity.ItemId.SanitizeLogValue(), turn.Profile.ItemId.SanitizeLogValue());

            return null;
        }

        // A model that asked for the handoff and then said nothing still hands over: the bridge line below is sent for it.
        if (string.IsNullOrWhiteSpace(reply) && !outcome.HandoffRequested)
        {
            _logger.LogWarning("The AI completion returned no content for Activity {ActivityId}.", turn.Activity.ItemId.SanitizeLogValue());

            return null;
        }

        if (reply.Contains(HangupMarker, StringComparison.Ordinal))
        {
            outcome.HangupRequested = true;
            reply = reply.Replace(HangupMarker, string.Empty, StringComparison.Ordinal).Trim();
        }

        // The model ended with no words, or with only a marker: the neutral bridge line for a handoff, or a neutral sign-off.
        if (string.IsNullOrWhiteSpace(reply))
        {
            reply = outcome.HandoffRequested
                ? S["Thanks! I'm connecting you with a specialist who will continue from here."].Value
                : S["Thanks for your time. Goodbye."].Value;
        }

        return reply;
    }
}
