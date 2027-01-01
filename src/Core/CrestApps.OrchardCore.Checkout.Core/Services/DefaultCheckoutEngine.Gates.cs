using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The checks a payment goes through before any gate holds what it pays for, and the one that keeps a checkout still being
/// paid from expiring.
/// </summary>
public sealed partial class DefaultCheckoutEngine
{
    // The longest a checkout waits on a payment its provider hasn't settled, longer than any bank debit takes. After it, or
    // at once when the provider is gone, the payment is put in front of the store and the checkout expires.
    private static readonly TimeSpan _maxPaymentWait = TimeSpan.FromDays(30);

    // How long a payment whose provider can't be resolved is still waited on: a provider turned off for a moment, to change
    // its settings, comes back, and a buyer finishing 3-D Secure meanwhile must not find the checkout expired.
    private static readonly TimeSpan _maxMissingProviderWait = TimeSpan.FromDays(1);

    // A checkout waiting on its provider keeps the time it started waiting. The sweep asks the provider again on every run,
    // and bumping the time each run would keep an abandoned 3-D Secure checkout fresh for good, so it would never expire and
    // release the stock, coupon and tender it holds.
    private void MarkPaymentPending(CheckoutSession session)
    {
        if (session.Status == CheckoutSessionStatus.PaymentPending)
        {
            return;
        }

        session.Status = CheckoutSessionStatus.PaymentPending;
        session.ModifiedUtc = _clock.UtcNow;
    }

    // The network the payment comes from is kept on the checkout, so the card-testing protection counts a decline reported
    // later, by a webhook or the sweep, against it too, and so is whether that network is a proxy every buyer shares.
    private async Task KeepClientNetworkAsync(CheckoutSession session, string clientNetworkKey, bool networkIsProxy, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(clientNetworkKey) ||
            (session.TryGet<CheckoutClientInfo>(out var client) &&
                string.Equals(client.NetworkKey, clientNetworkKey, StringComparison.Ordinal) &&
                client.NetworkIsProxy == networkIsProxy))
        {
            return;
        }

        session.Put(new CheckoutClientInfo { NetworkKey = clientNetworkKey, NetworkIsProxy = networkIsProxy });
        session.ModifiedUtc = _clock.UtcNow;

        await _sessionStore.SaveAsync(session, cancellationToken);
    }

    // A provider that can't take this payment is refused before the gates run, so nothing is held for a payment that was
    // never going to be made, such as a pay link's transaction held by a Bank Transfer that may not settle a balance. A gate
    // may lower what is owed, never add an obligation, so the check after the gates still runs on what is left.
    private static PaymentBeginOutcome RefuseUnsupportedBeforeGates(TelemetryScope telemetry, ICheckoutPaymentProvider provider, CheckoutSession session, CheckoutInvoice invoice)
    {
        var obligations = CheckoutObligations.GetExpectedObligationIds(invoice);

        return obligations.Count > 0 &&
            !TryValidateCapabilities(provider, obligations, session.SettlesExistingBalance, session.SavePaymentMethod, out var error)
            ? Refused(telemetry, provider, "unsupported", PaymentBeginOutcome.Failure(error))
            : null;
    }

    // A checkout is expired only once the provider canceled every payment still open. Money that was taken, or that may be
    // taken without the payer, such as a bank debit still settling, always keeps the checkout: a person decides about one
    // that never gets an answer (IPaymentResolutionService). For a payment the payer only opened, the wait is bounded: one
    // whose provider is gone (turned off or uninstalled) can never be finished or canceled, and one whose cancel keeps
    // failing would otherwise hold the stock, coupon and tender for good. Such a payment is recorded for staff to check at
    // the gateway, and the checkout expires.
    private async Task<bool> KeepWhileStillPayingAsync(CheckoutSession session, CancellationToken cancellationToken)
    {
        var attempts = (await _attemptStore.GetBySessionAsync(session.SessionId, cancellationToken)).ToList();

        if (attempts.Any(attempt => attempt.State == PaymentAttemptState.Succeeded || attempt.IsInFlight()))
        {
            return true;
        }

        var open = attempts
            .Where(attempt => attempt.State is PaymentAttemptState.Created or PaymentAttemptState.Pending)
            .ToList();

        if (open.Count == 0)
        {
            return false;
        }

        var now = _clock.UtcNow;
        var missingSince = await TrackMissingProvidersAsync(session, open, now, cancellationToken);

        // A payment whose provider is there is waited on for the longest time a payment takes; one whose provider went
        // missing, for a day from when it was first found missing, as a provider turned off for a moment comes back. One
        // that never reached its missing provider holds nothing at the gateway, so it is not waited on.
        if (open.Any(attempt => missingSince.TryGetValue(attempt.ItemId, out var since)
            ? ReachedProvider(attempt) && now - since < _maxMissingProviderWait
            : !HasWaitedTooLong(session, attempt, _maxPaymentWait)))
        {
            await _session.SaveChangesAsync(cancellationToken);

            return true;
        }

        // A payment that never reached its provider has nothing to check at the gateway.
        foreach (var attempt in open.Where(ReachedProvider))
        {
            _logger.LogWarning("Attempt '{AttemptId}' of checkout '{SessionId}' never got a final answer from provider '{ProviderKey}'; the checkout expires and the payment is recorded for review.", attempt.ItemId, session.SessionId, attempt.ProviderKey);

            await _paymentIssues.RecordAsync(new PaymentIssue
            {
                Kind = PaymentIssueKinds.PaymentNotConfirmed,
                Message = "Check at the payment provider whether this payment was taken, and refund it if so: it never got a final answer, so its checkout expired and what it held was let go.",
                ReferenceType = "CheckoutSession",
                ReferenceId = session.SessionId,
                ProviderKey = attempt.ProviderKey,
                ProviderReference = attempt.ProviderReference,
                Amount = attempt.ExpectedAmount + attempt.ExpectedTaxAmount,
                Currency = attempt.Currency ?? session.Currency,
            }, cancellationToken);
        }

        return false;
    }

    // Keeps on the checkout when each open attempt first found its provider missing, and forgets an attempt whose provider is
    // back or that is no longer open. The checkout is saved only when that changed, without touching when it was modified.
    private async Task<IReadOnlyDictionary<string, DateTime>> TrackMissingProvidersAsync(CheckoutSession session, List<PaymentAttempt> open, DateTime now, CancellationToken cancellationToken)
    {
        var tracked = session.GetOrCreate<CheckoutMissingPaymentProviders>();
        var current = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        foreach (var attempt in open.Where(attempt => _providerResolver.GetProvider(attempt.ProviderKey) is null))
        {
            current[attempt.ItemId] = tracked.SinceUtc.TryGetValue(attempt.ItemId, out var since) ? since : now;
        }

        if (current.Count != tracked.SinceUtc.Count || current.Any(pair => !tracked.SinceUtc.TryGetValue(pair.Key, out var since) || since != pair.Value))
        {
            tracked.SinceUtc = current;
            session.Put(tracked);

            await _sessionStore.SaveAsync(session, cancellationToken);
        }

        return current;
    }

    // Whether the provider was asked for the payment and named it, so it may hold something there.
    internal static bool ReachedProvider(PaymentAttempt attempt)
        => !string.IsNullOrEmpty(attempt.ProviderReference) || !string.IsNullOrEmpty(attempt.TransactionId);

    private bool HasWaitedTooLong(CheckoutSession session, PaymentAttempt attempt, TimeSpan limit)
    {
        var since = attempt.CreatedUtc != default ? attempt.CreatedUtc : session.ModifiedUtc;

        return _clock.UtcNow - since >= limit;
    }
}
