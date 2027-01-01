using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core.Models;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Stripe.Services;

public sealed partial class StripeCheckoutPaymentProvider
{
    private const string AwaitingCardStatus = "requires_payment_method";
    private const string DeclinedReason = "Too many cards were declined for the first payment of this subscription.";
    private const string RolledBackReason = "The checkout this subscription belonged to was rolled back.";

    // Cancels a payment only while Stripe says it took nothing and waits for another card, the state a decline leaves it
    // in (CancelPaymentContext.OnlyIfUnpaid). Never refunds: a payment that succeeded, is processing, holds an
    // authorization or waits for the buyer to authenticate is left alone, whatever the local attempt says. One paid between
    // the read and the cancel stays paid too, because Stripe cancels no PaymentIntent that succeeded. CancelAsync catches
    // what Stripe throws.
    private async Task<PaymentCancelResult> CancelUnpaidAsync(PaymentAttempt attempt)
    {
        if (IsSubscriptionReference(attempt.ProviderReference))
        {
            // A subscription waits for its first payment while it is incomplete; once that invoice is paid it is active.
            var subscription = await _subscriptionService.GetAsync(attempt.ProviderReference);

            if (subscription is null || subscription.LatestInvoicePaid || !string.Equals(subscription.Status, "incomplete", StringComparison.Ordinal))
            {
                return PaymentCancelResult.Failure($"The Stripe subscription is '{subscription?.Status}', not waiting for its first payment.");
            }

            // Waiting for its first payment isn't the same as waiting for a card: the payment of the first invoice may be with
            // the buyer's bank (3-D Secure), processing or just taken, which Stripe shows on the payment first.
            if (IsPaymentIntentReference(subscription.LatestPaymentId))
            {
                var payment = await _paymentIntentService.RetrieveAsync(new RetrievePaymentIntentRequest { PaymentIntentId = subscription.LatestPaymentId });

                if (payment?.Status != AwaitingCardStatus)
                {
                    return PaymentCancelResult.Failure($"The first payment of the Stripe subscription is '{payment?.Status}', not waiting for another card.");
                }
            }

            // Canceling the subscription leaves its open first invoice payable, so that invoice is voided too, which ends
            // the client secret the cards were tried against.
            return await CancelSubscriptionAsync(attempt, voidOpenInvoice: true, DeclinedReason);
        }

        var intent = await _paymentIntentService.RetrieveAsync(new RetrievePaymentIntentRequest
        {
            PaymentIntentId = attempt.ProviderReference,
        });

        if (intent.Status == "canceled")
        {
            return PaymentCancelResult.Success();
        }

        if (intent.Status != AwaitingCardStatus)
        {
            return PaymentCancelResult.Failure($"The Stripe PaymentIntent is '{intent.Status}', not waiting for another card.");
        }

        await _paymentIntentService.CancelAsync(new CancelPaymentIntentRequest
        {
            PaymentIntentId = intent.Id,
            CancellationReason = "abandoned",
            IdempotencyKey = "cancel_" + attempt.ItemId,
        });

        return PaymentCancelResult.Success();
    }

    // Every cancel of a subscription whose attempt isn't paid (declined, set aside because the total changed, or because
    // the buyer paid another way) voids its open first invoice first: canceling alone leaves that invoice payable, and a
    // void fails for one the buyer paid in the meantime, so what the buyer now pays for is never canceled. Only a paid
    // subscription, rolled back with its checkout, is canceled as it is.
    private async Task<PaymentCancelResult> CancelSubscriptionAsync(PaymentAttempt attempt, bool voidOpenInvoice, string reason)
    {
        try
        {
            await _subscriptionService.CancelAsync(new CancelSubscriptionRequest
            {
                SubscriptionId = attempt.ProviderReference,
                AtPeriodEnd = false,
                Reason = string.IsNullOrWhiteSpace(reason) ? RolledBackReason : reason,
                IdempotencyKey = "cancel_" + attempt.ItemId,
                VoidOpenInvoice = voidOpenInvoice,
            });

            return PaymentCancelResult.Success();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to cancel Stripe subscription '{SubscriptionId}' for checkout attempt '{AttemptId}'.", attempt.ProviderReference, attempt.ItemId);

            return PaymentCancelResult.Failure("The Stripe subscription could not be canceled.");
        }
    }

    // Whether nothing is taken until the payer enters a card or confirms the payment. One they are approving at their bank, or
    // that Stripe is processing, may be taken at any moment.
    private static bool AwaitsPayer(PaymentIntentDetails payment)
        => payment?.Status is AwaitingCardStatus or "requires_confirmation";

    // The same for the first payment of an agreement, which only the payment shows: the agreement is incomplete all along.
    private async Task<bool> AwaitsPayerAsync(SubscriptionDetails subscription)
    {
        if (!string.Equals(subscription.Status, "incomplete", StringComparison.Ordinal) || !IsPaymentIntentReference(subscription.LatestPaymentId))
        {
            return false;
        }

        try
        {
            return AwaitsPayer(await _paymentIntentService.RetrieveAsync(new RetrievePaymentIntentRequest { PaymentIntentId = subscription.LatestPaymentId }));
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "The first payment '{PaymentIntentId}' of the Stripe subscription '{SubscriptionId}' couldn't be read, so it may be on its way.", subscription.LatestPaymentId, subscription.Id);

            return false;
        }
    }

    // What Stripe canceled, or let run out of time, ended without a card being declined. A decline leaves the payment waiting
    // for another card, and is reported when it happens.
    private static PaymentVerificationResult EndedWithoutDecline(string transactionId, string currency, GatewayMode gatewayMode)
        => new()
        {
            Status = PaymentStatus.Failed,
            EndedWithoutDecline = true,
            TransactionId = transactionId,
            Currency = currency,
            GatewayMode = gatewayMode,
        };
}
