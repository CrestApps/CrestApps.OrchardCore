using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Handlers;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

// What follows the failure of a checkout.
public sealed partial class DefaultCheckoutEngine
{
    /// <summary>
    /// Does what follows the failure of a checkout again when a handler couldn't do its part, or when it was rolled back, for
    /// example because the stock it let go of changed at the same moment. Until then the checkout keeps what it held, such as
    /// the balance of a gift card. Call it in a scope that has nothing else to save.
    /// </summary>
    /// <param name="sessionId">The checkout. Nothing happens unless it failed and its failure isn't finished.</param>
    internal async Task FinishFailureAsync(string sessionId)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + sessionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            _logger.LogWarning("Checkout '{SessionId}' is in use, so what it held may not be let go.", sessionId);

            return;
        }

        await using (locker)
        {
            var session = await _sessionStore.GetAsync(sessionId, CancellationToken.None);

            if (session?.Status == CheckoutSessionStatus.Failed &&
                session.TryGet<CheckoutFailure>(out var failure) &&
                !failure.IsFinished)
            {
                await FinishFailureAsync(session, new CheckoutFlow(session), failure.Reason);
            }
        }
    }

    // The failure is stored by now, so what follows it is done even when the caller stopped waiting.
    private async Task FinishFailureAsync(CheckoutSession session, CheckoutFlow flow, string reason)
    {
        var context = new CheckoutFlowFailedContext(flow);
        var isFinished = true;

        foreach (var handler in _handlers)
        {
            try
            {
                await handler.FailedAsync(context);
            }
            catch (Exception exception) when (exception is not ConcurrencyException && !exception.IsFatal())
            {
                // What the other handlers do is kept. A conflict isn't caught: the scope saves nothing any more after it, so
                // a caller that went on would lose what it does next without knowing.
                isFinished = false;

                _logger.LogError(exception, "{Handler} couldn't handle the failure of checkout '{SessionId}'.", handler.GetType().Name, session.SessionId);
            }
        }

        KeepFailure(session, reason, isFinished);

        // A failed handler may change the session, for example to stop naming an account it deleted as the owner, and the
        // commit that stored the failure detached it, so it is saved again, together with what the handlers did.
        await _sessionStore.SaveAsync(session, CancellationToken.None);
        await _session.SaveChangesAsync(CancellationToken.None);
    }
}
