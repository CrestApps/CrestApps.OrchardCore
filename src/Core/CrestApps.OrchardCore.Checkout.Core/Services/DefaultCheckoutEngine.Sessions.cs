using CrestApps.OrchardCore.Checkout.Core.Indexes;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

// Reading a checkout whose lock is held.
public sealed partial class DefaultCheckoutEngine
{
    // Returns the checkout for a caller that holds its lock. One that has ended is returned as it is stored, whatever copy of it
    // the request has.
    private async Task<CheckoutSession> GetLockedAsync(string sessionId, CancellationToken cancellationToken)
    {
        var session = await _sessionStore.GetAsync(sessionId, cancellationToken);

        if (session is null || IsTerminal(session.Status))
        {
            return session;
        }

        var stored = await _session.QueryIndex<CheckoutSessionIndex>(index => index.SessionId == sessionId).FirstOrDefaultAsync(cancellationToken);

        if (stored is null || !IsTerminal(stored.Status))
        {
            return session;
        }

        _session.Detach(session);

        return await _sessionStore.GetAsync(sessionId, cancellationToken);
    }
}
