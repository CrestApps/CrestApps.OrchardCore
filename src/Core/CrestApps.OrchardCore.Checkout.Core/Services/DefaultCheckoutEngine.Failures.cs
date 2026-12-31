using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Handlers;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

// What follows the failure of a checkout.
public sealed partial class DefaultCheckoutEngine
{
    /// <summary>
    /// Does what follows the failure of a checkout again when it was rolled back, for example because the stock it let go of
    /// changed at the same moment. Until then the checkout keeps what it held, such as the balance of a gift card. Call it in
    /// a scope that has nothing else to save.
    /// </summary>
    /// <param name="sessionId">The checkout. Nothing happens unless it failed and its failure isn't finished.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    internal async Task FinishFailureAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + sessionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            _logger.LogWarning("Checkout '{SessionId}' is in use, so what it held may not be let go.", sessionId);

            return;
        }

        await using (locker)
        {
            var session = await _sessionStore.GetAsync(sessionId, cancellationToken);

            if (session?.Status == CheckoutSessionStatus.Failed &&
                session.TryGet<CheckoutFailure>(out var failure) &&
                !failure.IsFinished)
            {
                await FinishFailureAsync(session, new CheckoutFlow(session), failure.Reason, cancellationToken);
            }
        }
    }

    // A failed handler may change the session, for example to stop naming an account it deleted as the owner, and the commit
    // that stored the failure detached it, so it is saved again, together with what the handlers did.
    private async Task FinishFailureAsync(CheckoutSession session, CheckoutFlow flow, string reason, CancellationToken cancellationToken)
    {
        await _handlers.InvokeAsync((handler, context) => handler.FailedAsync(context), new CheckoutFlowFailedContext(flow), _logger);

        KeepFailure(session, reason, isFinished: true);

        await _sessionStore.SaveAsync(session, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }
}
