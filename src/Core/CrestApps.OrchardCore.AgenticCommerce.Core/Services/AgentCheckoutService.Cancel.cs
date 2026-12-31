using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// Canceling the store checkout an agent's checkout is paid through, which the buyer can be paying at that moment.
/// </summary>
public sealed partial class AgentCheckoutService
{
    // Returns null when the store checkout is canceled. The buyer can be paying it from the hand-off page: the agent
    // is then told so instead of that it is canceled.
    private async Task<AgentCheckoutResult> CancelStoreCheckoutAsync(AgentCheckout checkout, AgentCheckoutContext context, string reason, CancellationToken cancellationToken)
    {
        var canceled = string.IsNullOrEmpty(checkout.CheckoutSessionId)
            ? null
            : await _engine.CancelAsync(checkout.CheckoutSessionId, reason, cancellationToken);

        switch (canceled?.Status)
        {
            case CheckoutCompletionStatus.AlreadyCompleted:
                await RefreshAsync(checkout, cancellationToken);

                return AgentCheckoutResult.Fail(
                    AgentCheckoutFailure.InvalidState,
                    S["The checkout can't be canceled any more."],
                    checkout,
                    await SyncAsync(checkout, context, cancellationToken));

            case CheckoutCompletionStatus.Pending:
                // Another request has the store checkout. What this one read of it is old by now, so nothing is synced or saved.
                return AgentCheckoutResult.Fail(AgentCheckoutFailure.Busy, S["Another request is changing this checkout. Try again in a moment."]);

            default:
                return null;
        }
    }

    // Lets go of the store checkout, so a new one can be started for other items. One the buyer paid, or is paying, is kept
    // with its order: a new one would have them pay again.
    private async Task<bool> ReleaseAsync(AgentCheckout checkout, CheckoutSession session, List<AgentCheckoutMessage> messages, CancellationToken cancellationToken)
    {
        var closed = session?.Status == CheckoutSessionStatus.Pending
            ? await _engine.CancelUnlessPaidAsync(session.SessionId, "The agent changed the items.", cancellationToken)
            : null;

        if (session?.Status == CheckoutSessionStatus.Completed || closed?.Status == CheckoutCompletionStatus.AlreadyCompleted)
        {
            MarkCompleted(checkout);

            return false;
        }

        if (closed?.Status == CheckoutCompletionStatus.Pending)
        {
            messages.Add(AgentCheckoutMessage.Error(AgentMessageCodes.InvalidState, null, S["The buyer may be paying this checkout, so its items can't be changed now. Try again in a moment."]));

            return false;
        }

        await NoteBuyerAsync(checkout, session, cancellationToken);

        checkout.CheckoutSessionId = null;
        checkout.OrderId = null;
        checkout.AppliedLines = null;
        checkout.AppliedContact = null;
        checkout.AppliedFulfillment = null;

        return true;
    }

    // New items need a new store checkout. The old one is let go of before anything is changed, so a change that comes as the
    // buyer pays is refused as a whole: it is answered without the checkout, so nothing of it is saved.
    private async Task<AgentCheckoutResult> ApplyAsync(AgentCheckout checkout, AgentCheckoutUpdate update, CancellationToken cancellationToken)
    {
        if (update.Lines is not null && !string.Equals(Fingerprint(Normalize(update.Lines)), checkout.AppliedLines, StringComparison.Ordinal))
        {
            var problems = new List<AgentCheckoutMessage>();

            if (!await ReleaseAsync(checkout, await GetSessionAsync(checkout, cancellationToken), problems, cancellationToken))
            {
                return problems.Count == 0 ? PaidMeanwhile() : AgentCheckoutResult.Fail(AgentCheckoutFailure.Busy, problems[0].Content);
            }
        }

        Apply(checkout, update);

        return null;
    }

    // Ends the store checkout whose time ran out, and returns whether the agent's expires with it: not when the buyer paid it
    // meanwhile.
    private async Task<bool> TryExpireStoreCheckoutAsync(AgentCheckout checkout, CancellationToken cancellationToken)
    {
        if (await _engine.ExpireAsync(checkout.CheckoutSessionId, cancellationToken) is not { Status: CheckoutCompletionStatus.AlreadyCompleted })
        {
            return true;
        }

        MarkCompleted(checkout);

        return false;
    }

    // The buyer paid the checkout as it was while the agent changed it. It is answered without the checkout, so nothing of the
    // change is saved; the agent reads the checkout again.
    private AgentCheckoutResult PaidMeanwhile()
        => AgentCheckoutResult.Fail(AgentCheckoutFailure.InvalidState, S["The checkout can't be changed any more."]);
}
