using CrestApps.OrchardCore.Checkout.Services;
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
    // in (CancelPaymentContext.OnlyIfUnpaid), or, with awaitingBuyer (CancelPaymentContext.NeverRefund), also while it
    // waits for the buyer to confirm or authenticate. Never refunds: a payment that succeeded, is processing or holds an
    // authorization is left alone, whatever the local attempt says. One paid between the read and the cancel stays paid
    // too, because Stripe cancels no PaymentIntent that succeeded. CancelAsync catches what Stripe throws.
    private async Task<PaymentCancelResult> CancelUnpaidAsync(PaymentAttempt attempt, bool awaitingBuyer = false, string reason = null)
    {
        if (IsSubscriptionReference(attempt.ProviderReference))
        {
            // A subscription waits for its first payment while it is incomplete; once that invoice is paid it is active.
            var subscription = await _subscriptionService.GetAsync(attempt.ProviderReference);

            if (subscription is null || subscription.LatestInvoicePaid || !string.Equals(subscription.Status, "incomplete", StringComparison.Ordinal))
            {
                return PaymentCancelResult.Failure($"The Stripe subscription is '{subscription?.Status}', not waiting for its first payment.");
            }

            // Canceling the subscription leaves its open first invoice payable, so that invoice is voided too, which ends
            // the client secret the cards were tried against.
            return await CancelSubscriptionAsync(attempt, voidOpenInvoice: true, awaitingBuyer ? reason : DeclinedReason);
        }

        var intent = await _paymentIntentService.RetrieveAsync(new RetrievePaymentIntentRequest
        {
            PaymentIntentId = attempt.ProviderReference,
        });

        if (intent.Status == "canceled")
        {
            return PaymentCancelResult.Success();
        }

        if (intent.Status != AwaitingCardStatus && !(awaitingBuyer && intent.Status is "requires_confirmation" or "requires_action"))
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
}
