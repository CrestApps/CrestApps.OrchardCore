using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Entities;
using Stripe;
using Stripe.Terminal;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// A card presented on a Stripe Terminal reader at a register. The server tells the reader to collect the payment
/// (Stripe's server-driven integration), so the till app needs no Stripe SDK: it begins the payment with the reader's
/// id and asks whether it completed. It's offered only for a register's sale.
/// </summary>
public sealed class StripeTerminalPaymentProvider : ICheckoutPaymentProvider, ICheckoutPaymentProviderAvailability, ICheckoutPaymentProviderDescription, ICheckoutPaymentRefundProvider
{
    /// <summary>
    /// The provider data a till sends the reader's id in.
    /// </summary>
    public const string ReaderIdDataKey = "readerId";

    private readonly StripeClient _stripeClient;
    private readonly IOptionsMonitor<StripeOptions> _options;
    private readonly IStripeRefundService _refundService;
    private readonly IPaymentAttemptStore _attemptStore;
    private readonly IPaymentIssueRecorder _paymentIssues;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public StripeTerminalPaymentProvider(
        StripeClient stripeClient,
        IOptionsMonitor<StripeOptions> options,
        IStripeRefundService refundService,
        IPaymentAttemptStore attemptStore,
        ILogger<StripeTerminalPaymentProvider> logger,
        IStringLocalizer<StripeTerminalPaymentProvider> stringLocalizer,
        IPaymentIssueRecorder paymentIssues = null)
    {
        _stripeClient = stripeClient;
        _options = options;
        _refundService = refundService;
        _attemptStore = attemptStore;
        _paymentIssues = paymentIssues;
        _logger = logger;
        S = stringLocalizer;
        Capabilities.GatewayMode = options.CurrentValue?.IsLive == true ? GatewayMode.Live : GatewayMode.Testing;
    }

    public string Key
        => StripeConstants.TerminalProviderKey;

    public string DisplayName
        => S["Card on a Stripe reader"];

    public string Description
        => S["The buyer taps, inserts or swipes their card on the register's Stripe Terminal reader."];

    public PaymentProviderCapabilities Capabilities { get; } = new()
    {
        SupportsOneTimePayments = true,
        SupportsRefunds = true,
    };

    public Task<bool> IsAvailableAsync(ICheckoutFlowSession session, CancellationToken cancellationToken = default)
        => Task.FromResult(_options.CurrentValue.IsConfigured && session is not null && session.TryGet<CheckoutCounterSale>(out _));

    public async Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Session is not { } session || !session.TryGet<CheckoutCounterSale>(out _))
        {
            return PaymentBeginResult.Failure(S["A reader payment is only for a sale rung up at a register."]);
        }

        if (context.ProviderData is null || !context.ProviderData.TryGetValue(ReaderIdDataKey, out var readerId) || string.IsNullOrWhiteSpace(readerId))
        {
            return PaymentBeginResult.Failure(S["Say which Stripe reader takes the card."]);
        }

        var attempt = context.Attempt;

        try
        {
            // A begin sent again for the same attempt reuses its payment rather than charging the card twice.
            var paymentIntents = new PaymentIntentService(_stripeClient);
            var paymentIntent = string.IsNullOrEmpty(attempt.ProviderReference)
                ? await paymentIntents.CreateAsync(new PaymentIntentCreateOptions
                {
                    Amount = StripeCurrency.ToMinorUnits(attempt.ExpectedAmount + attempt.ExpectedTaxAmount, attempt.Currency),
                    Currency = attempt.Currency.ToLowerInvariant(),
                    AllowedPaymentMethodTypes = ["card_present"],
                    CaptureMethod = "automatic",
                    Metadata = new Dictionary<string, string>
                    {
                        ["checkoutSessionId"] = session.SessionId,
                        ["paymentAttemptId"] = attempt.ItemId,
                    },
                }, new RequestOptions { IdempotencyKey = "terminal-pi-" + attempt.ItemId }, cancellationToken)
                : await paymentIntents.GetAsync(attempt.ProviderReference, cancellationToken: cancellationToken);

            await new ReaderService(_stripeClient).ProcessPaymentIntentAsync(readerId.Trim(), new ReaderProcessPaymentIntentOptions
            {
                PaymentIntent = paymentIntent.Id,
            }, cancellationToken: cancellationToken);

            // The reader collects the card; the checkout asks Stripe whether it was paid.
            return PaymentBeginResult.Success(paymentIntent.Id);
        }
        catch (StripeException exception)
        {
            _logger.LogWarning(exception, "The Stripe reader '{ReaderId}' couldn't take the payment of checkout '{SessionId}'.", readerId, session.SessionId);

            return PaymentBeginResult.Failure(S["The reader couldn't take the payment: {0}", exception.StripeError?.Message ?? exception.Message]);
        }
    }

    public async Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var attempt = context.Attempt;

        if (string.IsNullOrEmpty(attempt.ProviderReference))
        {
            return new PaymentVerificationResult { Status = PaymentStatus.Unknown };
        }

        try
        {
            var paymentIntent = await new PaymentIntentService(_stripeClient).GetAsync(attempt.ProviderReference, cancellationToken: cancellationToken);

            return paymentIntent.Status switch
            {
                "succeeded" => new PaymentVerificationResult
                {
                    Status = PaymentStatus.Succeeded,
                    ReportsAuthoritativeAmount = true,
                    TransactionId = paymentIntent.Id,
                    Amount = StripeCurrency.FromMinorUnits(paymentIntent.AmountReceived, paymentIntent.Currency) - attempt.ExpectedTaxAmount,
                    TaxAmount = attempt.ExpectedTaxAmount,
                    TaxSnapshot = attempt.TaxSnapshot,
                    Currency = paymentIntent.Currency.ToUpperInvariant(),
                    GatewayMode = paymentIntent.Livemode ? GatewayMode.Live : GatewayMode.Testing,
                },
                "canceled" => new PaymentVerificationResult { Status = PaymentStatus.Failed, EndedWithoutDecline = true, Currency = attempt.Currency },

                // A declined card puts the payment back to wanting a card, with the decline as its last error; the
                // till then takes the card again as a new payment.
                "requires_payment_method" when paymentIntent.LastPaymentError is not null => new PaymentVerificationResult { Status = PaymentStatus.Failed, Currency = attempt.Currency },

                // Waiting for the card on the reader, or for the bank.
                _ => new PaymentVerificationResult { Status = PaymentStatus.Unknown, Currency = attempt.Currency },
            };
        }
        catch (StripeException exception)
        {
            _logger.LogWarning(exception, "The Stripe reader payment '{PaymentIntentId}' couldn't be checked.", attempt.ProviderReference);

            return new PaymentVerificationResult { Status = PaymentStatus.Unknown, CouldNotCheck = true, Currency = attempt.Currency };
        }
    }

    public async Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (string.IsNullOrEmpty(context.Attempt?.ProviderReference))
        {
            return PaymentCancelResult.Success();
        }

        var service = new PaymentIntentService(_stripeClient);

        try
        {
            await service.CancelAsync(context.Attempt.ProviderReference, cancellationToken: cancellationToken);
        }
        catch (StripeException exception)
        {
            _logger.LogWarning(exception, "The Stripe reader payment '{PaymentIntentId}' couldn't be canceled.", context.Attempt.ProviderReference);

            // The store's Stripe account doesn't know the payment, such as after a switch to other keys, and never will: there is
            // nothing to cancel in it.
            if (exception.StripeError?.Code == "resource_missing" && !context.VoidOnly && !context.OnlyIfUnpaid)
            {
                return PaymentCancelResult.Success();
            }

            // Stripe refuses to cancel a reader payment that succeeded or is processing, and one canceled already (on the
            // reader, say), which is simply canceled.
            var found = await VerifyAsync(new VerifyPaymentContext { Session = context.Session, Attempt = context.Attempt }, cancellationToken);

            if (found.EndedWithoutDecline)
            {
                return PaymentCancelResult.Success();
            }

            if (found.Status == PaymentStatus.Succeeded && !context.VoidOnly && !context.OnlyIfUnpaid)
            {
                await RecordTakenAsync(context.Attempt, found, cancellationToken);
            }

            // Every caller learns that a payment the buyer made stands, so it is never recorded as canceled while Stripe keeps
            // the money.
            return PaymentCancelResult.Pending();
        }

        return PaymentCancelResult.Success();
    }

    // The card was charged just before the sale was voided. The payment is recorded as taken, so the sweep doesn't ask to
    // cancel it for good. The site doesn't give the money back by itself: staff are told to, and when they can't be told, the
    // payment stays open and the next sweep tries again.
    private async Task RecordTakenAsync(PaymentAttempt attempt, PaymentVerificationResult taken, CancellationToken cancellationToken)
    {
        if (_paymentIssues is not null)
        {
            if (!await _paymentIssues.RecordAsync(new PaymentIssue
            {
                Kind = PaymentIssueKinds.RefundFailed,
                Message = S["The sale was voided, but the card on the reader had been charged already. Refund this payment in the Stripe dashboard."],
                ReferenceType = "CheckoutSession",
                ReferenceId = attempt.SessionId,
                ProviderKey = attempt.ProviderKey,
                ProviderReference = taken.TransactionId,
                Amount = taken.Amount + taken.TaxAmount,
                Currency = attempt.Currency,
            }, cancellationToken))
            {
                return;
            }

            attempt.ReportedIssues = [.. attempt.ReportedIssues ?? [], PaymentIssueKinds.RefundFailed];
        }

        attempt.State = PaymentAttemptState.Succeeded;
        attempt.TransactionId = taken.TransactionId;
        attempt.GatewayMode = taken.GatewayMode;
        attempt.ConfirmedAmount = taken.Amount;
        attempt.ConfirmedTaxAmount = taken.TaxAmount;

        await _attemptStore.UpdateAsync(attempt, cancellationToken);
    }

    public async Task<PaymentRefundResult> RefundAsync(RefundPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(context.OriginalTransactionId);

        try
        {
            var refund = await _refundService.CreateAsync(new CreateRefundRequest
            {
                PaymentIntentId = context.OriginalTransactionId,
                Amount = context.Amount,
                Currency = context.Currency,
                Reason = "requested_by_customer",
                IdempotencyKey = context.IdempotencyKey,
            });

            return refund.Status switch
            {
                "succeeded" => PaymentRefundResult.Success(refund.Id, StripeCurrency.FromMinorUnits(refund.Amount, refund.Currency), refund.Currency, context.GatewayMode),
                "failed" or "canceled" => PaymentRefundResult.Failed(refund.Status, refund.FailureReason),
                _ => PaymentRefundResult.Pending(refund.Id, context.GatewayMode),
            };
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to refund the Stripe reader payment '{TransactionId}'.", context.OriginalTransactionId);

            return PaymentRefundResult.Failed("stripe_error", exception.Message);
        }
    }
}
