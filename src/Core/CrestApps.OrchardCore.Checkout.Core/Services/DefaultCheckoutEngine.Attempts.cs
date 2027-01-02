using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Setting aside the payment attempts a checkout no longer needs: one begun for another total, one begun for an
/// obligation the invoice no longer has, one begun with another payment method, and those of a checkout that is canceled.
/// </summary>
public sealed partial class DefaultCheckoutEngine
{
    private const string SupersededReason = "The total changed before it was paid.";
    private const string OtherMethodReason = "The buyer paid with another payment method.";

    // Said to the buyer too: neither trying again nor another payment method would help until the first one is back.
    private const string ProviderUnavailableMessage = "A payment for this checkout was started with a payment method that isn't available right now, so it can't be paid another way yet. Try again later, or contact the store.";

    // The attempts of one obligation and provider that are over: declined, canceled or set aside.
    private static int CountEndedAttempts(IEnumerable<PaymentAttempt> attempts, string obligationId, string providerKey)
        => attempts.Count(candidate =>
            string.Equals(candidate.ObligationId, obligationId, StringComparison.Ordinal) &&
            string.Equals(candidate.ProviderKey, providerKey, StringComparison.OrdinalIgnoreCase) &&
            (candidate.State is PaymentAttemptState.Failed or PaymentAttemptState.Canceled || candidate.IsSuperseded));

    private static bool MatchesInvoice(PaymentAttempt attempt, CheckoutInvoice invoice)
    {
        var (amount, taxAmount) = GetObligationAmounts(invoice, attempt.ObligationId);

        return attempt.ExpectedAmount == amount && attempt.ExpectedTaxAmount == taxAmount;
    }

    // An attempt begun for another total is set aside only once its provider says it took nothing and has canceled it, as
    // an edit's release does: one set aside here alone kept its client secret live at the provider, and the declines
    // against it named an attempt nothing counted. A payment the buyer finished in another tab is never dropped.
    private async Task<bool> TrySupersedeAsync(CheckoutSession session, PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        // A payment that may be taken without anyone doing anything more is never set aside.
        if (attempt.IsInFlight())
        {
            return false;
        }

        if (_providerResolver.GetProvider(attempt.ProviderKey) is { } provider)
        {
            try
            {
                // A provider that defers payment says "succeeded" as soon as it is begun, though no money moved.
                if (attempt.State == PaymentAttemptState.Pending && provider.Capabilities?.DefersPayment != true)
                {
                    var verification = await provider.VerifyAsync(new VerifyPaymentContext { Session = session, Attempt = attempt }, cancellationToken);

                    if (verification.Status == PaymentStatus.Succeeded)
                    {
                        _logger.LogWarning("Attempt '{AttemptId}' of checkout '{SessionId}' was paid before the total changed, so it stands.", attempt.ItemId, session.SessionId);

                        return false;
                    }

                    if (verification.Status == PaymentStatus.Processing)
                    {
                        return false;
                    }
                }

                // Never refunds: a payment the buyer finished between the check above and this cancel stands.
                var canceled = await provider.CancelAsync(new CancelPaymentContext { Session = session, Attempt = attempt, Reason = SupersededReason, VoidOnly = true }, cancellationToken);

                if (!canceled.Succeeded)
                {
                    _logger.LogWarning("Attempt '{AttemptId}' of checkout '{SessionId}' could not be canceled before setting it aside, so it stands: {Error}", attempt.ItemId, session.SessionId, canceled.ErrorMessage);

                    return false;
                }
            }
            catch (Exception exception) when (exception is not (OperationCanceledException or global::YesSql.ConcurrencyException))
            {
                _logger.LogWarning(exception, "Could not check attempt '{AttemptId}' of checkout '{SessionId}' before setting it aside, so it stands.", attempt.ItemId, session.SessionId);

                return false;
            }
        }

        await SupersedeAsync(attempt, cancellationToken);

        return true;
    }

    // Why no payment may be begun next to the ones other providers made for this obligation, or null once they are all set
    // aside.
    private async Task<BegunObligation> RefuseSecondPaymentAsync(
        CheckoutSession session,
        string providerKey,
        string obligationId,
        List<PaymentAttempt> existingAttempts,
        CancellationToken cancellationToken)
        => await ReleaseOtherProvidersAsync(session, providerKey, obligationId, existingAttempts, cancellationToken) switch
        {
            CheckoutPaymentReleaseResult.Released => null,
            CheckoutPaymentReleaseResult.ProviderUnavailable => new BegunObligation
            {
                ProviderError = ProviderUnavailableMessage,
                BuyerMessage = ProviderUnavailableMessage,
            },
            _ => new BegunObligation
            {
                ProviderError = "A payment for this checkout is already under way with another payment method. Finish it, or try again in a few minutes.",
            },
        };

    // Sets aside the live attempts other providers made for this obligation. Everything is left as it is when one of them was
    // paid, can't be checked, or its provider won't confirm it's canceled.
    private async Task<CheckoutPaymentReleaseResult> ReleaseOtherProvidersAsync(
        CheckoutSession session,
        string providerKey,
        string obligationId,
        List<PaymentAttempt> existingAttempts,
        CancellationToken cancellationToken)
    {
        var others = existingAttempts
            .Where(candidate =>
                string.Equals(candidate.ObligationId, obligationId, StringComparison.Ordinal) &&
                !string.Equals(candidate.ProviderKey, providerKey, StringComparison.OrdinalIgnoreCase) &&
                !candidate.IsSuperseded &&
                candidate.State is PaymentAttemptState.Created or PaymentAttemptState.Pending or PaymentAttemptState.Succeeded)
            .ToList();

        foreach (var other in others)
        {
            if (other.State == PaymentAttemptState.Succeeded)
            {
                return CheckoutPaymentReleaseResult.PaymentInProgress;
            }

            if (MayHaveReachedProvider(other, _clock.UtcNow))
            {
                return CheckoutPaymentReleaseResult.PaymentInProgress;
            }

            if (_providerResolver.GetProvider(other.ProviderKey) is not { } otherProvider)
            {
                // Turned off or uninstalled, so the payment can be neither checked nor canceled. One that is on its way, or
                // that reached the provider, may still take the money; one that never did holds nothing there.
                if (other.IsInFlight())
                {
                    return CheckoutPaymentReleaseResult.PaymentInProgress;
                }

                if (ReachedProvider(other))
                {
                    return CheckoutPaymentReleaseResult.ProviderUnavailable;
                }

                await SetAsideForAnotherMethodAsync(other, existingAttempts, cancellationToken);

                continue;
            }

            try
            {
                if (other.State is PaymentAttemptState.Pending or PaymentAttemptState.Created)
                {
                    var verification = await otherProvider.VerifyAsync(new VerifyPaymentContext { Session = session, Attempt = other }, cancellationToken);

                    if (verification.Status == PaymentStatus.Succeeded)
                    {
                        _logger.LogWarning("Attempt '{AttemptId}' of checkout '{SessionId}' was paid through '{ProviderKey}', so no payment is begun with '{NewProviderKey}'.", other.ItemId, session.SessionId, other.ProviderKey, providerKey);

                        return CheckoutPaymentReleaseResult.PaymentInProgress;
                    }

                    if (verification.Status == PaymentStatus.Processing)
                    {
                        return CheckoutPaymentReleaseResult.PaymentInProgress;
                    }
                }

                var canceled = await otherProvider.CancelAsync(
                    new CancelPaymentContext
                    {
                        Session = session,
                        Attempt = other,
                        Reason = OtherMethodReason,

                        // A payment taken between the check above and this cancel stands; it is never refunded here.
                        VoidOnly = true,
                    },
                    cancellationToken);

                if (!canceled.Succeeded)
                {
                    return CheckoutPaymentReleaseResult.PaymentInProgress;
                }
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Could not set aside attempt '{AttemptId}' of checkout '{SessionId}', so no payment is begun with '{ProviderKey}'.", other.ItemId, session.SessionId, providerKey);

                return CheckoutPaymentReleaseResult.PaymentInProgress;
            }

            await SetAsideForAnotherMethodAsync(other, existingAttempts, cancellationToken);
        }

        return CheckoutPaymentReleaseResult.Released;
    }

    // An attempt still Created, with no reference, is one whose begin may have ended without the provider's answer (a server
    // error, a timeout): the provider may have charged it anyway. Until the provider can be expected to find it, nothing is set
    // aside.
    internal static bool MayHaveReachedProvider(PaymentAttempt attempt, DateTime utcNow)
        => attempt.State == PaymentAttemptState.Created &&
            string.IsNullOrEmpty(attempt.ProviderReference) &&
            attempt.CreatedUtc != default &&
            utcNow - attempt.CreatedUtc < _unansweredBeginWindow;

    private async Task SetAsideForAnotherMethodAsync(PaymentAttempt attempt, List<PaymentAttempt> existingAttempts, CancellationToken cancellationToken)
    {
        attempt.State = PaymentAttemptState.Canceled;
        attempt.IsSuperseded = true;
        attempt.FailureReason = OtherMethodReason;

        await _attemptStore.UpdateAsync(attempt, cancellationToken);
        existingAttempts.Remove(attempt);
    }

    // A checkout that ended while its provider wouldn't confirm the cancellation still has a payment that may settle. The
    // provider is asked to cancel it again, which voids it, or gives the money back when it was taken meanwhile, so nothing
    // is ever kept for a checkout that ended.
    private async Task ReleaseEndedAsync(CheckoutSession session, CancellationToken cancellationToken)
    {
        // The caller can have read a payment while it was open that succeeded since and was listed for a refund.
        await ReloadPaymentsAsync(session.SessionId, cancellationToken);

        var attempts = await _attemptStore.GetBySessionAsync(session.SessionId, cancellationToken);

        if (attempts?.Any(attempt => attempt.IsOpen()) != true)
        {
            return;
        }

        await CancelAndSaveAttemptsAsync(session, "The checkout ended before the payment was confirmed.", cancellationToken);
    }

    // Cancels what the customer began and didn't pay, and says whether nothing is left open. Nothing is touched when money
    // was taken or may have been. What was canceled is kept even when something else of the checkout stays open, and the
    // checkout then goes to the back of the sweep's queue, so one that can't be closed doesn't keep the others from it.
    private async Task<bool> TryVoidAttemptsAsync(CheckoutSession session, string reason, CancellationToken cancellationToken)
    {
        var attempts = await _attemptStore.GetBySessionAsync(session.SessionId, cancellationToken) ?? [];

        if (attempts.Any(attempt => attempt.State == PaymentAttemptState.Succeeded || attempt.IsInFlight()))
        {
            return false;
        }

        if (await CancelAttemptsAsync(session, reason, voidOnly: true, cancellationToken))
        {
            return true;
        }

        session.ModifiedUtc = _clock.UtcNow;

        await _sessionStore.SaveAsync(session, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return false;
    }

    // Releases remote resources for a checkout the customer abandoned. A provider that reports the
    // cancellation as unconfirmed leaves the attempt pending for the reconciliation sweep rather than being
    // recorded as canceled on our word alone.
    private async Task<bool> CancelAttemptsAsync(CheckoutSession session, string reason, bool voidOnly, CancellationToken cancellationToken)
    {
        var attempts = await _attemptStore.GetBySessionAsync(session.SessionId, cancellationToken);
        var allClosed = true;

        foreach (var attempt in attempts)
        {
            if (attempt.State is not (PaymentAttemptState.Created or PaymentAttemptState.Pending))
            {
                continue;
            }

            var provider = _providerResolver.GetProvider(attempt.ProviderKey);

            if (provider is null)
            {
                allClosed = false;

                continue;
            }

            try
            {
                var result = await provider.CancelAsync(
                    new CancelPaymentContext
                    {
                        Session = session,
                        Attempt = attempt,
                        Reason = reason,
                        VoidOnly = voidOnly,
                    },
                    cancellationToken);

                if (!result.Succeeded)
                {
                    allClosed = false;

                    continue;
                }

                attempt.State = PaymentAttemptState.Canceled;
                attempt.FailureReason = reason;

                await _attemptStore.UpdateAsync(attempt, cancellationToken);
            }
            catch (Exception exception) when (exception is not global::YesSql.ConcurrencyException)
            {
                allClosed = false;

                _logger.LogError(exception, "Failed to cancel attempt '{AttemptId}' of checkout '{SessionId}'.", attempt.ItemId, session.SessionId);
            }
        }

        return allClosed;
    }

    // What keeps a checkout from being canceled.
    private enum CancelRule
    {
        // Nothing does.
        Always,

        // Money that was taken, or that the provider doesn't confirm can't be.
        UnlessPaid,

        // That too, and a payment whose provider was turned off.
        WhenNothingCanBePaid,
    }

    private async Task<bool> MayCancelAsync(CheckoutSession session, string reason, CancelRule rule, CancellationToken cancellationToken)
        => rule switch
        {
            CancelRule.UnlessPaid => await TryVoidUnlessPaidAsync(session, reason, cancellationToken),
            CancelRule.WhenNothingCanBePaid => await TryVoidAttemptsAsync(session, reason, cancellationToken),
            _ => true,
        };

    // Only the provider knows of a payment the buyer just made, and it refuses to void one that was taken or is on its way. A
    // payment whose provider was turned off can't be asked about, and isn't waited for.
    private async Task<bool> TryVoidUnlessPaidAsync(CheckoutSession session, string reason, CancellationToken cancellationToken)
        => await TryVoidAttemptsAsync(session, reason, cancellationToken) ||
            (await _attemptStore.GetBySessionAsync(session.SessionId, cancellationToken) ?? []).All(attempt =>
                attempt.State != PaymentAttemptState.Succeeded &&
                !attempt.IsInFlight() &&
                (!attempt.IsOpen() || _providerResolver.GetProvider(attempt.ProviderKey) is null));

    // Reads the checkout as it is stored, with the session's lock held. What the caller read before waiting for the lock is
    // forgotten first, since YesSql answers with that copy: a checkout that completed meanwhile would be canceled and its
    // payment listed for a refund, and one that was canceled would be completed.
    private async Task<CheckoutSession> ReadStoredAsync(string sessionId, bool withPayments, CancellationToken cancellationToken)
    {
        if (await _sessionStore.GetAsync(sessionId, cancellationToken) is not { } known)
        {
            return null;
        }

        if (withPayments)
        {
            await ReloadPaymentsAsync(sessionId, cancellationToken);
        }

        _session.Detach(known);

        return await _sessionStore.GetAsync(sessionId, cancellationToken);
    }

    private async Task ReloadPaymentsAsync(string sessionId, CancellationToken cancellationToken)
    {
        foreach (var attempt in await _attemptStore.GetBySessionAsync(sessionId, cancellationToken) ?? [])
        {
            await _attemptStore.ReloadAsync(attempt.ItemId, cancellationToken);
        }
    }

    // Ends the checkout. A payment that succeeded is left as it is, and nothing looks at a canceled checkout again, so what
    // the handlers record about it is committed with the cancellation: one that fails keeps the checkout from being canceled.
    private async Task EndAsCanceledAsync(CheckoutSession session, string reason, CancellationToken cancellationToken)
    {
        var canceling = new CheckoutFlowCancelingContext(new CheckoutFlow(session), reason);

        try
        {
            foreach (var handler in _handlers)
            {
                await handler.CancelingAsync(canceling, cancellationToken);
            }
        }
        catch
        {
            // What a handler wrote before this one failed isn't saved with whatever the caller saves next.
            await _session.CancelAsync();

            throw;
        }

        session.Status = CheckoutSessionStatus.Canceled;
        session.ModifiedUtc = _clock.UtcNow;

        await _sessionStore.SaveAsync(session, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }

    // Cancels the payments still open of a checkout that is canceled, after everything else: a provider can take long, fail or
    // commit on its own. It has a unit of work of its own, since a payment that changes at the same moment leaves a session that
    // saves nothing any more, and whoever canceled the checkout goes on with theirs. That one just committed and holds no copy of
    // the payments, so they aren't read in it here either. The sweep cancels what stays open.
    private async Task CancelOpenPaymentsAsync(CheckoutSession session, string reason)
    {
        try
        {
            if (ShellScope.Current is null)
            {
                await CancelAndSaveAttemptsAsync(session, reason, CancellationToken.None);

                return;
            }

            await ShellScope.UsingChildScopeAsync(scope => ActivatorUtilities.CreateInstance<DefaultCheckoutEngine>(scope.ServiceProvider)
                .CancelAndSaveAttemptsAsync(session, reason, CancellationToken.None));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The open payments of canceled checkout '{SessionId}' couldn't be canceled right away; the sweep will finish it.", session.SessionId);
        }
    }

    private async Task CancelAndSaveAttemptsAsync(CheckoutSession session, string reason, CancellationToken cancellationToken)
    {
        await CancelAttemptsAsync(session, reason, voidOnly: false, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }

    private async Task SupersedeAsync(PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        attempt.State = PaymentAttemptState.Canceled;
        attempt.IsSuperseded = true;
        attempt.FailureReason = SupersededReason;

        await _attemptStore.UpdateAsync(attempt, cancellationToken);
    }

    // Attempts begun for obligations the invoice no longer has, such as a card payment begun before a gift card was
    // applied that now pays everything, are set aside, so they neither keep the checkout waiting nor get charged.
    private async Task SupersedeUnexpectedAttemptsAsync(CheckoutSession session, IReadOnlyCollection<string> expectedObligations, CancellationToken cancellationToken)
    {
        foreach (var attempt in await _attemptStore.GetBySessionAsync(session.SessionId, cancellationToken))
        {
            if (attempt.State is PaymentAttemptState.Created or PaymentAttemptState.Pending &&
                !attempt.IsSuperseded &&
                !expectedObligations.Contains(attempt.ObligationId))
            {
                await TrySupersedeAsync(session, attempt, cancellationToken);
            }
        }
    }

    // An off-session payment is marked on its attempt, so a decline reported later by a webhook or the sweep is not counted
    // against the payer.
    private static PaymentAttempt CreateAttempt(CheckoutSession session, CheckoutInvoice invoice, ICheckoutPaymentProvider provider, string obligationId, bool offSession)
    {
        var (amount, taxAmount) = GetObligationAmounts(invoice, obligationId);

        var attempt = new PaymentAttempt
        {
            ItemId = IdGenerator.GenerateId(),
            SessionId = session.SessionId,
            ReferenceType = session.ReferenceType,
            ReferenceId = session.ReferenceId,
            ProviderKey = provider.Key,
            ObligationId = obligationId,
            ExpectedAmount = amount,
            ExpectedTaxAmount = taxAmount,
            Currency = invoice.Currency,
            State = PaymentAttemptState.Created,
            TaxSnapshot = invoice.TaxSnapshot,
            IsOffSession = offSession,

            // Kept from the start, so a payment that is never verified still says which environment it was made in.
            GatewayMode = provider.Capabilities?.GatewayMode ?? GatewayMode.Live,
        };

        // The key is derived from everything that defines the charge, so retrying the same charge collapses at
        // the provider while a genuinely different charge (a changed amount or currency) gets a new key.
        attempt.IdempotencyKey = $"checkout_{session.SessionId}_{obligationId}_{Money.ToMinorUnits(amount + taxAmount, invoice.Currency)}_{invoice.Currency}";

        return attempt;
    }
}
