using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Modules;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// A generic <see cref="ICheckoutPaymentProvider"/> that settles a one-time checkout payment through a
/// Stripe PaymentIntent, and an <see cref="ICheckoutPaymentRefundProvider"/> that refunds it. It is the
/// piece that lets any checkout — subscriptions today, a future storefront tomorrow — collect a card
/// payment through Stripe without depending on the subscription-specific endpoints. All money crosses the
/// Stripe boundary through <see cref="StripeCurrency"/>, and verification always queries Stripe's
/// authoritative API rather than trusting a cached webhook so an obligation is never marked paid when the
/// gateway actually failed.
/// </summary>
public sealed class StripeCheckoutPaymentProvider : ICheckoutPaymentProvider, ICheckoutPaymentRefundProvider, ICheckoutSavedPaymentMethodProvider
{
    // Tells a charge of a saved payment method, made without the payer, from a payment made in a browser.
    internal const string OffSessionMetadataKey = "off_session";

    // Stripe's search can run behind what Stripe did, so "nothing found" only counts once the charge is this old.
    private static readonly TimeSpan _searchLag = TimeSpan.FromHours(1);

    // Stripe replays an idempotency key for a day. After that no repeat of the charge can still be under way, and a charge
    // the search doesn't know was never made.
    private static readonly TimeSpan _idempotencyWindow = TimeSpan.FromHours(24);

    private readonly IStripePaymentIntentService _paymentIntentService;
    private readonly IStripePaymentMethodService _paymentMethodService;
    private readonly IStripeSubscriptionService _subscriptionService;
    private readonly IStripeRefundService _refundService;
    private readonly IStripeCheckoutCustomerResolver _customerResolver;
    private readonly IStripeWalletService _walletService;
    private readonly IPaymentRefundStore _refundStore;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StripeCheckoutPaymentProvider"/> class.
    /// </summary>
    /// <param name="paymentIntentService">The Stripe PaymentIntent service.</param>
    /// <param name="paymentMethodService">The Stripe payment method service, used to describe a saved card.</param>
    /// <param name="subscriptionService">The Stripe subscription service, used to verify recurring obligations.</param>
    /// <param name="refundService">The Stripe refund service.</param>
    /// <param name="customerResolver">The resolver for the customer this checkout belongs to.</param>
    /// <param name="walletService">The signed-in buyer's saved cards.</param>
    /// <param name="refundStore">The durable refund ledger used to record compensation refunds.</param>
    /// <param name="clock">The clock used to stamp refund completion.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer used for the display name.</param>
    public StripeCheckoutPaymentProvider(
        IStripePaymentIntentService paymentIntentService,
        IStripePaymentMethodService paymentMethodService,
        IStripeSubscriptionService subscriptionService,
        IStripeRefundService refundService,
        IStripeCheckoutCustomerResolver customerResolver,
        IStripeWalletService walletService,
        IPaymentRefundStore refundStore,
        IClock clock,
        ILogger<StripeCheckoutPaymentProvider> logger,
        IStringLocalizer<StripeCheckoutPaymentProvider> stringLocalizer)
    {
        _paymentIntentService = paymentIntentService;
        _paymentMethodService = paymentMethodService;
        _subscriptionService = subscriptionService;
        _refundService = refundService;
        _customerResolver = customerResolver;
        _walletService = walletService;
        _refundStore = refundStore;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// The provider data key naming one of the signed-in buyer's saved cards to pay with.
    /// </summary>
    public const string SavedCardDataKey = "savedCardId";

    /// <summary>
    /// The provider data key asking to keep the card typed in for the signed-in buyer's next purchases.
    /// </summary>
    public const string RememberCardDataKey = "rememberCard";

    /// <inheritdoc/>
    public string Key => StripeConstants.ProcessorKey;

    /// <inheritdoc/>
    public string DisplayName => S["Credit or debit card (Stripe)"];

    /// <inheritdoc/>
    public PaymentProviderCapabilities Capabilities { get; } = new()
    {
        SupportsOneTimePayments = true,

        // Recurring is honored by StripeRecurringPaymentProvider, which creates a real Stripe subscription
        // for the obligation. The two capabilities share this provider key, so verification and cancellation
        // below handle both a PaymentIntent and a subscription reference.
        SupportsRecurringPayments = true,
        SupportsHostedCheckout = false,
        SupportsEmbeddedElements = true,
        SupportsCombinedOneTimeAndRecurring = true,
        CollectsTaxDynamically = false,
        SupportsRefunds = true,

        // A card authenticated for future use while the payer is present can be charged again without them.
        SupportsSavedPaymentMethods = true,

        // A shared payment token or a Google Pay token an AI agent brought is charged here, with no browser.
        AcceptsDelegatedCredentials = true,

        // A 3-D Secure result the agent got is imported with the payment (Stripe's "Import 3D Secure results").
        AcceptsExternalAuthentication = true,
    };

    /// <inheritdoc/>
    public async Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Attempt);

        var attempt = context.Attempt;

        // Stripe charges a single gross amount; the checkout composed it from the taxable base plus the
        // tax it determined, so the intent is created for base + tax.
        var grossAmount = attempt.ExpectedAmount + attempt.ExpectedTaxAmount;

        if (CheckoutPaymentDataKeys.IsSet(context.ProviderData, CheckoutPaymentDataKeys.OffSession))
        {
            return await ChargeSavedPaymentMethodAsync(context, grossAmount);
        }

        if (CheckoutPaymentDataKeys.GetValue(context.ProviderData, CheckoutPaymentDataKeys.DelegatedCredential) is not null)
        {
            return await ChargeDelegatedCredentialAsync(context, grossAmount);
        }

        var paymentMethodId = CheckoutPaymentDataKeys.GetValue(context.ProviderData, StripeRecurringPaymentProvider.PaymentMethodDataKey);
        var savePaymentMethod = CheckoutPaymentDataKeys.IsSet(context.ProviderData, CheckoutPaymentDataKeys.SavePaymentMethod);

        // A signed-in buyer pays with one of their saved cards, or keeps the card they typed for next time. Both are
        // their own choice at checkout, unlike a card kept for charges made without them.
        var wallet = await TryWalletAsync(context, paymentMethodId, grossAmount, savePaymentMethod);

        if (wallet is not null)
        {
            return wallet;
        }

        if (savePaymentMethod && string.IsNullOrEmpty(paymentMethodId))
        {
            // A card can only be kept if the browser tokenized it first. Taking the payment anyway would leave
            // nothing to charge later, which the caller asked for and would only find out about on the due date.
            return PaymentBeginResult.Failure(S["The card could not be saved for later payments. Please enter it again."]);
        }

        try
        {
            // When the same checkout also establishes a recurring agreement, the browser tokenizes one
            // reusable payment method and confirms every obligation with it. Stripe attaches that payment
            // method to a customer, and then refuses to confirm an intent that does not name the same one,
            // so a setup fee billed alongside a plan has to be created against that customer. A checkout
            // with no recurring obligation sends no payment method here and stays customer-less.
            var customerId = await _customerResolver.ResolveAsync(
                context.Session,
                attempt.SessionId,
                paymentMethodId,
                CheckoutPaymentDataKeys.GetValue(context.ProviderData, StripeRecurringPaymentProvider.CustomerDataKey));

            if (savePaymentMethod && string.IsNullOrEmpty(customerId))
            {
                return PaymentBeginResult.Failure(S["The card could not be saved for later payments. Please try again."]);
            }

            var response = await _paymentIntentService.CreateForCheckoutAsync(new CreateCheckoutPaymentIntentRequest
            {
                Amount = grossAmount,
                Currency = attempt.Currency,
                CustomerId = customerId,

                // A card that is kept is tied to the intent, so the one the payer authenticates now is the one
                // charged later.
                PaymentMethodId = savePaymentMethod ? paymentMethodId : null,
                SaveForOffSessionUse = savePaymentMethod,

                // A stable idempotency key makes retrying BeginAsync return the same PaymentIntent instead
                // of creating a duplicate charge.
                IdempotencyKey = attempt.IdempotencyKey,
                Metadata = new Dictionary<string, string>
                {
                    ["checkout_attempt_id"] = attempt.ItemId,
                    ["checkout_session_id"] = attempt.SessionId,
                },
            });

            return new PaymentBeginResult
            {
                Succeeded = true,
                ProviderReference = response.Id,
                ClientSecret = response.ClientSecret,
                RequiresAction = true,
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create a Stripe PaymentIntent for checkout attempt '{AttemptId}'.", attempt.ItemId);

            return PaymentBeginResult.Failure(ex.Message);
        }
    }

    // Returns the begun payment when the buyer chose a saved card or to keep their card; null to begin it as usual.
    private async Task<PaymentBeginResult> TryWalletAsync(BeginPaymentContext context, string paymentMethodId, decimal grossAmount, bool savePaymentMethod)
    {
        var savedCardId = CheckoutPaymentDataKeys.GetValue(context.ProviderData, SavedCardDataKey);
        var rememberCard = CheckoutPaymentDataKeys.IsSet(context.ProviderData, RememberCardDataKey);
        var ownerId = context.Session?.OwnerId;

        if ((string.IsNullOrEmpty(savedCardId) && !rememberCard) || savePaymentMethod)
        {
            return null;
        }

        // Saved cards belong to accounts; a guest's request naming one is refused rather than charged.
        if (string.IsNullOrEmpty(ownerId))
        {
            return string.IsNullOrEmpty(savedCardId) ? null : PaymentBeginResult.Failure(S["Sign in to pay with a saved card."]);
        }

        var attempt = context.Attempt;
        string customerId;
        string cardId;

        if (!string.IsNullOrEmpty(savedCardId))
        {
            if (await _walletService.FindCardAsync(ownerId, savedCardId) is null)
            {
                return PaymentBeginResult.Failure(S["That saved card isn't available. Choose another, or enter a card."]);
            }

            customerId = await _walletService.GetCustomerIdAsync(ownerId);
            cardId = savedCardId;
        }
        else
        {
            if (string.IsNullOrEmpty(paymentMethodId))
            {
                return PaymentBeginResult.Failure(S["The card could not be saved. Please enter it again."]);
            }

            CheckoutContactInfo contact = null;
            if (context.Session is not null)
            {
                global::OrchardCore.Entities.EntityExtensions.TryGet(context.Session, out contact);
            }

            customerId = await _walletService.EnsureCustomerAsync(ownerId, contact?.DisplayName, contact?.Email);
            cardId = paymentMethodId;
        }

        if (string.IsNullOrEmpty(customerId))
        {
            return PaymentBeginResult.Failure(S["Your saved cards are unavailable right now. Please enter a card."]);
        }

        try
        {
            var response = await _paymentIntentService.CreateForCheckoutAsync(new CreateCheckoutPaymentIntentRequest
            {
                Amount = grossAmount,
                Currency = attempt.Currency,
                CustomerId = customerId,
                PaymentMethodId = cardId,
                SaveForOnSessionUse = string.IsNullOrEmpty(savedCardId),
                IdempotencyKey = attempt.IdempotencyKey,
                Metadata = new Dictionary<string, string>
                {
                    ["checkout_attempt_id"] = attempt.ItemId,
                    ["checkout_session_id"] = attempt.SessionId,
                },
            });

            return new PaymentBeginResult
            {
                Succeeded = true,
                ProviderReference = response.Id,
                ClientSecret = response.ClientSecret,
                RequiresAction = true,
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create a Stripe PaymentIntent with a saved card for checkout attempt '{AttemptId}'.", attempt.ItemId);

            return PaymentBeginResult.Failure(ex.Message);
        }
    }

    /// <inheritdoc/>
    public async Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Attempt);

        var attempt = context.Attempt;

        var couldNotSearch = false;

        if (string.IsNullOrEmpty(attempt.ProviderReference))
        {
            // A begin whose answer never arrived (a Stripe server error, a timeout) may still have made the
            // PaymentIntent. When Stripe has one for this attempt, it's recorded on the attempt and verified like any
            // other, so a charge Stripe took is never left unseen.
            var (reference, searched) = await FindPaymentIntentAsync(attempt);

            // Stripe finds a new payment only after a while.
            couldNotSearch = reference is null && (!searched || !IsSearchable(attempt));

            if (reference is null && searched && attempt.IsUnanswered && IsOlderThan(attempt, _idempotencyWindow) && IsSearchable(attempt))
            {
                return new PaymentVerificationResult
                {
                    Status = PaymentStatus.Failed,
                    FailureKind = PaymentFailureKinds.Retryable,
                    FailureReason = S["Stripe never answered this charge and has no payment for it a day later, so no money was taken."].Value,
                };
            }

            attempt.ProviderReference = reference;
        }

        if (string.IsNullOrEmpty(attempt.ProviderReference))
        {
            // The attempt was created but the PaymentIntent was never begun, so there is nothing to
            // confirm yet. Leave the obligation outstanding rather than inventing a settlement.
            return new PaymentVerificationResult
            {
                Status = PaymentStatus.Unknown,
                CouldNotCheck = couldNotSearch,
            };
        }

        // A recurring obligation is settled by a Stripe subscription, not a PaymentIntent. Reading the
        // subscription back is the only way to know whether its first invoice was actually paid.
        if (IsSubscriptionReference(attempt.ProviderReference))
        {
            return await VerifySubscriptionAsync(attempt);
        }

        PaymentIntentDetails intent;

        try
        {
            intent = await _paymentIntentService.RetrieveAsync(new RetrievePaymentIntentRequest
            {
                PaymentIntentId = attempt.ProviderReference,
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve Stripe PaymentIntent '{PaymentIntentId}' for checkout attempt '{AttemptId}'.", attempt.ProviderReference, attempt.ItemId);

            // A transient retrieval failure is not an authoritative outcome; leave the attempt pending so a
            // later reconciliation can settle it.
            return new PaymentVerificationResult
            {
                Status = PaymentStatus.Unknown,
                CouldNotCheck = true,
            };
        }

        // A version that didn't record it on the attempt yet had Stripe keep it with the charge.
        attempt.IsOffSession |= intent.IsOffSessionCharge;

        var gatewayMode = intent.LiveMode ? GatewayMode.Live : GatewayMode.Testing;

        switch (intent.Status)
        {
            case "succeeded":
                // Stripe reports the gross it actually collected. The tax is the immutable amount the
                // checkout captured on the attempt, so the net base the framework validates is the gross
                // Stripe collected minus that tax. This both settles the correct net/tax split and lets the
                // framework reject a settlement whose gross fell short of what was expected.
                var grossCharged = StripeCurrency.FromMinorUnits(intent.AmountReceived, intent.Currency);
                var taxAmount = attempt.ExpectedTaxAmount;
                var netCharged = grossCharged - taxAmount;

                return new PaymentVerificationResult
                {
                    Status = PaymentStatus.Succeeded,
                    ReportsAuthoritativeAmount = true,
                    TransactionId = intent.Id,
                    Amount = netCharged,
                    TaxAmount = taxAmount,
                    TaxSnapshot = attempt.TaxSnapshot,
                    Currency = intent.Currency,
                    GatewayMode = gatewayMode,
                    RiskLevel = intent.RiskLevel,
                    RiskScore = intent.RiskScore,
                };

            case "canceled":
                return new PaymentVerificationResult
                {
                    Status = PaymentStatus.Failed,
                    TransactionId = intent.Id,
                    Currency = intent.Currency,
                    GatewayMode = gatewayMode,
                };

            case "processing" when attempt.IsOffSession:
                // Accepted, and nobody has anything left to do: Stripe settles it, which takes days for a bank debit.
                return new PaymentVerificationResult
                {
                    Status = PaymentStatus.Processing,
                    Currency = intent.Currency,
                    GatewayMode = gatewayMode,
                };

            case "requires_payment_method" when attempt.IsOffSession:
                // A charge made without the payer that ended here was refused, and no browser will ever try it again.
                return new PaymentVerificationResult
                {
                    Status = PaymentStatus.Failed,
                    TransactionId = intent.Id,
                    Currency = intent.Currency,
                    GatewayMode = gatewayMode,
                    FailureKind = PaymentFailureKinds.Retryable,
                    FailureReason = intent.LastPaymentErrorMessage,
                };

            default:
                // requires_payment_method, requires_confirmation, requires_action, processing, ...: the
                // customer has not finished paying. Leave the obligation outstanding.
                return new PaymentVerificationResult
                {
                    Status = PaymentStatus.Unknown,
                    Currency = intent.Currency,
                    GatewayMode = gatewayMode,
                };
        }
    }

    /// <inheritdoc/>
    public async Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Attempt);

        var attempt = context.Attempt;

        if (string.IsNullOrEmpty(attempt.ProviderReference))
        {
            // A begin whose answer never arrived may still have made the PaymentIntent: it's voided, or refunded when it
            // was paid, like any other.
            var (reference, searched) = await FindPaymentIntentAsync(attempt);

            if (reference is null && attempt.IsUnanswered && (!searched || !IsSearchable(attempt)))
            {
                // The card may have been charged and the search may not know yet. Saying it's canceled would let the same
                // debt be charged again, so it stays open and is canceled, or refunded, once Stripe finds it.
                return PaymentCancelResult.Pending();
            }

            if (reference is null && context.VoidOnly && !searched)
            {
                return PaymentCancelResult.Pending();
            }

            attempt.ProviderReference = reference;
        }

        if (string.IsNullOrEmpty(attempt.ProviderReference))
        {
            // Nothing was created at the gateway, so there is nothing to void.
            return PaymentCancelResult.Success();
        }

        if (IsSubscriptionReference(attempt.ProviderReference))
        {
            return context.VoidOnly
                ? await VoidSubscriptionAsync(attempt)
                : await CancelSubscriptionAsync(attempt);
        }

        try
        {
            var intent = await _paymentIntentService.RetrieveAsync(new RetrievePaymentIntentRequest
            {
                PaymentIntentId = attempt.ProviderReference,
            });

            if (intent.Status == "canceled")
            {
                return PaymentCancelResult.Success();
            }

            if (context.VoidOnly && intent.Status is "succeeded" or "processing" or "requires_capture")
            {
                // The payer finished it. Stripe refuses to cancel a payment that moved on since this look, so a payer who is
                // approving it right now either pays it or can't any more, never both.
                return PaymentCancelResult.Pending();
            }

            if (intent.Status == "succeeded")
            {
                // The charge already went through, so compensation is a refund of the gross collected
                // rather than a void.
                return await CompensateSucceededChargeAsync(intent, attempt, cancellationToken);
            }

            await _paymentIntentService.CancelAsync(new CancelPaymentIntentRequest
            {
                PaymentIntentId = intent.Id,
                CancellationReason = "abandoned",
                IdempotencyKey = "cancel_" + attempt.ItemId,
            });

            return PaymentCancelResult.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to cancel Stripe PaymentIntent '{PaymentIntentId}' for checkout attempt '{AttemptId}'.", attempt.ProviderReference, attempt.ItemId);

            return PaymentCancelResult.Failure(ex.Message);
        }
    }

    /// <inheritdoc/>
    public async Task<SavedPaymentMethod> GetSavedPaymentMethodAsync(PaymentAttempt attempt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attempt);

        if (string.IsNullOrEmpty(attempt.ProviderReference) || IsSubscriptionReference(attempt.ProviderReference))
        {
            return null;
        }

        var intent = await _paymentIntentService.RetrieveAsync(new RetrievePaymentIntentRequest
        {
            PaymentIntentId = attempt.ProviderReference,
        });

        // Only a payment authenticated for future use left a card that can be charged without the customer. A
        // card used for one charge is attached to nothing Stripe would let us charge again.
        if (intent is null ||
            !string.Equals(intent.SetupFutureUsage, "off_session", StringComparison.Ordinal) ||
            string.IsNullOrEmpty(intent.CustomerId) ||
            string.IsNullOrEmpty(intent.PaymentMethodId))
        {
            return null;
        }

        return await StripeSavedPaymentMethods.DescribeAsync(_paymentMethodService, intent.CustomerId, intent.PaymentMethodId, intent.LiveMode);
    }

    // Charges a card kept on a customer, server-side. There is no browser to confirm anything, so the result is
    // final at once: accepted (and still verified against Stripe before it counts as paid) or declined.
    private async Task<PaymentBeginResult> ChargeDelegatedCredentialAsync(BeginPaymentContext context, decimal grossAmount)
    {
        var attempt = context.Attempt;

        // A delegated credential pays for this one checkout; Stripe refuses to keep it for later.
        if (CheckoutPaymentDataKeys.IsSet(context.ProviderData, CheckoutPaymentDataKeys.SavePaymentMethod) || attempt.ObligationId != CheckoutObligations.OneTime)
        {
            return PaymentBeginResult.Failure(S["A payment token an AI agent brings pays for one purchase; it can't be kept for later payments."]);
        }

        var authentication = ThreeDSecureResult.From(context.ProviderData);

        if (authentication is not null)
        {
            if (authentication.GetInvalidMember() is not null)
            {
                return PaymentBeginResult.Failure(S["The 3-D Secure result isn't complete or valid."]);
            }

            if (!authentication.AllowsPayment)
            {
                // A payment this attempt began earlier can't go ahead either, so nothing is left to confirm later.
                await TryCancelAsync(attempt, attempt.ProviderReference);

                var unauthenticated = PaymentBeginResult.Decline(S["The buyer's bank didn't authenticate them, so the payment wasn't taken."].Value, attempt.ProviderReference);

                // Stripe wasn't asked about an earlier charge of this attempt whose answer was lost.
                unauthenticated.RefusedBeforeCharging = true;

                return unauthenticated;
            }
        }

        var credentialType = CheckoutPaymentDataKeys.GetValue(context.ProviderData, CheckoutPaymentDataKeys.DelegatedCredentialType);

        // The same attempt was begun before and the bank asked the buyer to approve it: that PaymentIntent is confirmed
        // with the result, never a second one made for the same attempt.
        var confirmsEarlierPayment = authentication is not null && IsPaymentIntentReference(attempt.ProviderReference);

        ChargeDelegatedCredentialResponse response;

        try
        {
            response = confirmsEarlierPayment
                ? await _paymentIntentService.ConfirmDelegatedAsync(new ConfirmDelegatedCredentialRequest
                {
                    PaymentIntentId = attempt.ProviderReference,
                    CredentialType = credentialType,
                    Credential = CheckoutPaymentDataKeys.GetValue(context.ProviderData, CheckoutPaymentDataKeys.DelegatedCredential),
                    ThreeDSecure = ToImport(authentication),
                    IdempotencyKey = GetAuthenticationIdempotencyKey(attempt, authentication),
                })
                : await _paymentIntentService.ChargeDelegatedAsync(new ChargeDelegatedCredentialRequest
                {
                    Amount = grossAmount,
                    Currency = attempt.Currency,
                    CredentialType = credentialType,
                    Credential = CheckoutPaymentDataKeys.GetValue(context.ProviderData, CheckoutPaymentDataKeys.DelegatedCredential),
                    ReturnUrl = context.ReturnUrl,
                    IdempotencyKey = attempt.IdempotencyKey,
                    ThreeDSecure = authentication is null ? null : ToImport(authentication),
                    Metadata = new Dictionary<string, string>
                    {
                        ["checkout_attempt_id"] = attempt.ItemId,
                        ["checkout_session_id"] = attempt.SessionId,
                        ["delegated"] = "true",
                    },
                });
        }
        catch (Exception ex)
        {
            // A transport failure says nothing about the credential; the caller may try again with the same key.
            _logger.LogError(ex, "Failed to charge a delegated credential with Stripe for checkout attempt '{AttemptId}'.", attempt.ItemId);

            return PaymentBeginResult.Unresolved(ex.Message);
        }

        if (response.Succeeded)
        {
            return new PaymentBeginResult
            {
                Succeeded = true,
                ProviderReference = response.PaymentIntentId ?? attempt.ProviderReference,

                // Confirmed already; settlement is still decided by verifying the intent against Stripe.
                RequiresAction = false,
                CardBrand = response.CardBrand,
            };
        }

        if (response.RequiresAction)
        {
            return new PaymentBeginResult
            {
                Succeeded = true,
                ProviderReference = response.PaymentIntentId,
                RedirectUrl = response.RedirectUrl,
                RequiresAction = true,
                CardBrand = response.CardBrand,
            };
        }

        var reference = response.PaymentIntentId ?? (confirmsEarlierPayment ? attempt.ProviderReference : null);

        if (!response.Declined)
        {
            // Stripe's outcome is unknown (a server error, a rate limit, an idempotency conflict). The attempt keeps
            // its idempotency key and its PaymentIntent, so trying again replays whatever Stripe did rather than
            // making a second charge.
            _logger.LogWarning("Stripe didn't take the delegated credential for checkout attempt '{AttemptId}': {Error}", attempt.ItemId, response.ErrorMessage);

            return PaymentBeginResult.Unresolved(response.ErrorMessage ?? S["Stripe didn't take the payment. Try again."].Value);
        }

        if (confirmsEarlierPayment)
        {
            // The attempt ends here, so the PaymentIntent it began is canceled: nothing can confirm it later.
            await TryCancelAsync(attempt, reference);
        }

        if (response.RequiresAuthentication)
        {
            var refused = PaymentBeginResult.AuthenticationRequired(response.ErrorMessage ?? S["The buyer's bank asks them to approve the payment."].Value, reference);

            refused.CardBrand = response.CardBrand;

            return refused;
        }

        var declined = PaymentBeginResult.Decline(response.ErrorMessage ?? S["The payment was declined."].Value, reference);

        declined.CardBrand = response.CardBrand;
        declined.RefusedBeforeCharging = response.RefusedBeforeCharging;

        return declined;
    }

    // Stripe's form of a 3-D Secure result.
    internal static StripeThreeDSecureImport ToImport(ThreeDSecureResult authentication)
        => new()
        {
            Cryptogram = authentication.Cryptogram,
            ElectronicCommerceIndicator = authentication.ElectronicCommerceIndicator,
            TransactionId = authentication.TransactionId,
            Version = authentication.Version,
            AresTransStatus = authentication.TransactionStatus,
        };

    // A retry of the same result collapses at Stripe; a different result for the same payment is a new request.
    internal static string GetAuthenticationIdempotencyKey(PaymentAttempt attempt, ThreeDSecureResult authentication)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{authentication.TransactionId}|{authentication.Cryptogram}|{authentication.ElectronicCommerceIndicator}|{authentication.Version}"));

        return $"{attempt.IdempotencyKey}_3ds_{Convert.ToHexStringLower(hash.AsSpan(0, 8))}";
    }

    // Whether Stripe's search would have the payment by now. It is counted from the last request: a charge that was repeated
    // may have been made then.
    private bool IsSearchable(PaymentAttempt attempt)
        => IsOlderThan(attempt, _searchLag) && (attempt.AskedUtc is not { } askedUtc || _clock.UtcNow - askedUtc >= _searchLag);

    private bool IsOlderThan(PaymentAttempt attempt, TimeSpan age)
        => attempt.CreatedUtc != default && _clock.UtcNow - attempt.CreatedUtc >= age;

    // The PaymentIntent Stripe made for an attempt whose begin ended without Stripe's answer, or null, and whether Stripe
    // was searched at all: a search that failed says nothing, which is not the same as finding nothing.
    private async Task<(string Reference, bool Searched)> FindPaymentIntentAsync(PaymentAttempt attempt)
    {
        try
        {
            var reference = await _paymentIntentService.FindByCheckoutAttemptAsync(attempt.ItemId);

            return (string.IsNullOrEmpty(reference) ? null : reference, true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not search Stripe for a PaymentIntent of checkout attempt '{AttemptId}'.", attempt.ItemId);

            return (null, false);
        }
    }

    private static bool IsPaymentIntentReference(string providerReference)
        => providerReference is not null && providerReference.StartsWith("pi_", StringComparison.Ordinal);

    private async Task TryCancelAsync(PaymentAttempt attempt, string paymentIntentId)
    {
        if (!IsPaymentIntentReference(paymentIntentId))
        {
            return;
        }

        try
        {
            var intent = await _paymentIntentService.RetrieveAsync(new RetrievePaymentIntentRequest { PaymentIntentId = paymentIntentId });

            if (intent.Status is "succeeded" or "processing" or "canceled")
            {
                return;
            }

            await _paymentIntentService.CancelAsync(new CancelPaymentIntentRequest
            {
                PaymentIntentId = paymentIntentId,
                CancellationReason = "abandoned",
                IdempotencyKey = "cancel_" + attempt.ItemId,
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not cancel Stripe PaymentIntent '{PaymentIntentId}' of checkout attempt '{AttemptId}' after its 3-D Secure result was refused.", paymentIntentId, attempt.ItemId);
        }
    }

    private async Task<PaymentBeginResult> ChargeSavedPaymentMethodAsync(BeginPaymentContext context, decimal grossAmount)
    {
        var attempt = context.Attempt;
        var customerId = CheckoutPaymentDataKeys.GetValue(context.ProviderData, CheckoutPaymentDataKeys.SavedCustomerReference);
        var paymentMethodId = CheckoutPaymentDataKeys.GetValue(context.ProviderData, CheckoutPaymentDataKeys.SavedPaymentMethodReference);

        if (string.IsNullOrEmpty(customerId) || string.IsNullOrEmpty(paymentMethodId))
        {
            return PaymentBeginResult.Failure(S["There is no saved card to charge."]);
        }

        ChargeOffSessionResponse response;

        try
        {
            response = await _paymentIntentService.ChargeOffSessionAsync(new ChargeOffSessionRequest
            {
                Amount = grossAmount,
                Currency = attempt.Currency,
                CustomerId = customerId,
                PaymentMethodId = paymentMethodId,
                IdempotencyKey = attempt.IdempotencyKey,
                Metadata = new Dictionary<string, string>
                {
                    ["checkout_attempt_id"] = attempt.ItemId,
                    ["checkout_session_id"] = attempt.SessionId,
                    [OffSessionMetadataKey] = "true",
                },
            });
        }
        catch (Exception ex)
        {
            // A transport failure says nothing about the card, nor about the money: Stripe may have taken it and the
            // answer got lost. The caller keeps this attempt and its idempotency key until Stripe says which.
            _logger.LogError(ex, "Failed to charge a saved Stripe payment method for checkout attempt '{AttemptId}'.", attempt.ItemId);

            return PaymentBeginResult.Unresolved(ex.Message);
        }

        if (!response.Succeeded)
        {
            if (response.RequiresAuthentication)
            {
                return PaymentBeginResult.AuthenticationRequired(
                    S["The card's bank asked the cardholder to approve this payment, which cannot be done without them. The customer needs to pay it themselves."].Value,
                    response.PaymentIntentId);
            }

            if (!response.Declined)
            {
                // Stripe didn't decide the charge (a server error, a rate limit). The attempt keeps its idempotency
                // key, so the next try replays whatever Stripe did rather than charging the card again.
                _logger.LogWarning("Stripe didn't take the saved-card charge for checkout attempt '{AttemptId}': {Error}", attempt.ItemId, response.ErrorMessage);

                return PaymentBeginResult.Unresolved(response.ErrorMessage ?? S["Stripe didn't say whether it took the payment."].Value, response.PaymentIntentId);
            }

            var refusal = PaymentBeginResult.Decline(response.ErrorMessage ?? S["The card was declined."].Value, response.PaymentIntentId);
            refusal.RefusedBeforeCharging = response.RefusedBeforeCharging;

            return refusal;
        }

        return new PaymentBeginResult
        {
            Succeeded = true,
            ProviderReference = response.PaymentIntentId,

            // Confirmed already: nothing for a browser to do. Settlement is still decided by verifying the
            // intent against Stripe, never by this answer.
            RequiresAction = false,
        };
    }

    // Stripe object ids are prefixed by type, so the prefix is what tells a subscription agreement apart from
    // a single charge without having to store the distinction separately on the attempt.
    private static bool IsSubscriptionReference(string providerReference)
        => providerReference is not null && providerReference.StartsWith("sub_", StringComparison.Ordinal);

    // Verifies a recurring obligation. The agreement only counts as settled once Stripe reports the first
    // invoice paid: an 'active' subscription whose invoice is still open has collected nothing.
    private async Task<PaymentVerificationResult> VerifySubscriptionAsync(PaymentAttempt attempt)
    {
        SubscriptionDetails subscription;

        try
        {
            subscription = await _subscriptionService.GetAsync(attempt.ProviderReference);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve Stripe subscription '{SubscriptionId}' for checkout attempt '{AttemptId}'.", attempt.ProviderReference, attempt.ItemId);

            return new PaymentVerificationResult
            {
                Status = PaymentStatus.Unknown,
                CouldNotCheck = true,
            };
        }

        if (subscription is null)
        {
            return new PaymentVerificationResult
            {
                Status = PaymentStatus.Unknown,
                CouldNotCheck = true,
            };
        }

        var gatewayMode = subscription.LiveMode ? GatewayMode.Live : GatewayMode.Testing;
        var currency = subscription.Currency ?? attempt.Currency;

        // A trial has no first payment to confirm, yet the agreement is genuinely established, so it settles
        // the obligation for the amount actually collected, which is zero.
        var isTrial = string.Equals(subscription.Status, "trialing", StringComparison.OrdinalIgnoreCase);

        if (subscription.LatestInvoicePaid || isTrial)
        {
            var collectedNothing = isTrial && !subscription.LatestInvoicePaid;

            // A trial collects nothing, so neither the net nor the tax may be reported as charged.
            // Subtracting the expected tax from a zero gross would settle the obligation for a negative
            // amount, which is money the ledger would then believe was taken from the customer.
            var grossCharged = collectedNothing ? 0m : subscription.AmountPaid;
            var taxAmount = collectedNothing ? 0m : attempt.ExpectedTaxAmount;

            return new PaymentVerificationResult
            {
                Status = PaymentStatus.Succeeded,
                ReportsAuthoritativeAmount = true,
                TransactionId = subscription.LatestPaymentId ?? subscription.Id,
                Amount = grossCharged - taxAmount,
                TaxAmount = taxAmount,
                TaxSnapshot = attempt.TaxSnapshot,
                Currency = currency,
                GatewayMode = gatewayMode,
            };
        }

        switch (subscription.Status)
        {
            case "canceled":
            case "incomplete_expired":
                return new PaymentVerificationResult
                {
                    Status = PaymentStatus.Failed,
                    TransactionId = subscription.Id,
                    Currency = currency,
                    GatewayMode = gatewayMode,
                };

            default:
                // incomplete, past_due, unpaid, or paid-status not yet reported: the first cycle has not
                // collected, so the obligation stays outstanding for a later reconciliation.
                return new PaymentVerificationResult
                {
                    Status = PaymentStatus.Unknown,
                    Currency = currency,
                    GatewayMode = gatewayMode,
                };
        }
    }

    // Ends an agreement whose first payment was never made. Any other, such as an active one with an unpaid invoice, or one
    // Stripe can't be asked about, may have taken money or be about to, so it is left alone.
    private async Task<PaymentCancelResult> VoidSubscriptionAsync(PaymentAttempt attempt)
    {
        SubscriptionDetails subscription;

        try
        {
            subscription = await _subscriptionService.GetAsync(attempt.ProviderReference);

            if (subscription is null || subscription.LatestInvoicePaid || subscription.Status is not ("incomplete" or "incomplete_expired"))
            {
                return PaymentCancelResult.Pending();
            }

            if (IsPaymentIntentReference(subscription.LatestPaymentId) &&
                (await _paymentIntentService.RetrieveAsync(new RetrievePaymentIntentRequest { PaymentIntentId = subscription.LatestPaymentId }))?.Status is null or "succeeded" or "processing" or "requires_capture")
            {
                return PaymentCancelResult.Pending();
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to check Stripe subscription '{SubscriptionId}' of checkout attempt '{AttemptId}', so it isn't canceled yet.", attempt.ProviderReference, attempt.ItemId);

            return PaymentCancelResult.Pending();
        }

        // Stripe ended an expired one itself, and voided its invoice.
        return subscription.Status == "incomplete_expired"
            ? PaymentCancelResult.Success()
            : await CancelSubscriptionAsync(attempt);
    }

    // Rolls back a recurring agreement. Unlike a single charge there is nothing to void, so the agreement is
    // ended immediately: the checkout it belonged to is not completing, so the customer never gets what the
    // future cycles would have paid for.
    private async Task<PaymentCancelResult> CancelSubscriptionAsync(PaymentAttempt attempt)
    {
        try
        {
            await _subscriptionService.CancelAsync(new CancelSubscriptionRequest
            {
                SubscriptionId = attempt.ProviderReference,
                AtPeriodEnd = false,
                Reason = "The checkout this subscription belonged to was rolled back.",
                IdempotencyKey = "cancel_" + attempt.ItemId,
            });

            return PaymentCancelResult.Success();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to cancel Stripe subscription '{SubscriptionId}' for checkout attempt '{AttemptId}'.", attempt.ProviderReference, attempt.ItemId);

            return PaymentCancelResult.Failure(exception.Message);
        }
    }

    // Refunds a charge that already succeeded for an attempt the checkout is rolling back, and records that
    // refund in the durable refund ledger. Writing the ledger entry is not bookkeeping niceness: without it the
    // gateway's own 'charge.refunded' notification finds no local request, and the reconciliation service has to
    // quarantine a refund this application itself issued for an operator to resolve by hand. The record is
    // written before the gateway is called, exactly as the refund service does, so a crash cannot strand a real
    // refund.
    private async Task<PaymentCancelResult> CompensateSucceededChargeAsync(
        PaymentIntentDetails intent,
        PaymentAttempt attempt,
        CancellationToken cancellationToken)
    {
        var grossCharged = StripeCurrency.FromMinorUnits(intent.AmountReceived, intent.Currency);
        var idempotencyKey = "cancel_" + attempt.ItemId;

        // A retried cancellation must reuse the record the first attempt created rather than adding a second
        // one, so the refunded total is never double-counted against the charge.
        var record = await _refundStore.GetByIdempotencyKeyAsync(idempotencyKey, cancellationToken);

        if (record is null)
        {
            record = BuildCompensationRefund(intent, attempt, grossCharged, idempotencyKey);

            await _refundStore.CreateAsync(record, cancellationToken);
        }
        else if (record.Status is RefundStatus.Succeeded or RefundStatus.Failed or RefundStatus.Canceled)
        {
            // The gateway already reported a terminal outcome for this compensation; do not call it again.
            return record.Status == RefundStatus.Succeeded
                ? PaymentCancelResult.Success()
                : PaymentCancelResult.Failure(record.FailureReason ?? "The Stripe refund failed.");
        }

        RefundDetails refund;

        try
        {
            refund = await _refundService.CreateAsync(new CreateRefundRequest
            {
                PaymentIntentId = intent.Id,
                Amount = grossCharged,
                Currency = intent.Currency,
                Reason = "requested_by_customer",
                IdempotencyKey = idempotencyKey,
            });
        }
        catch (Exception exception)
        {
            // The gateway mutation is unconfirmed, so the refund stays non-terminal for a later reconciliation
            // rather than being reported as either done or failed.
            record.Status = RefundStatus.Pending;
            record.FailureReason = exception.Message;

            await _refundStore.UpdateAsync(record, cancellationToken);

            _logger.LogError(exception, "Failed to compensate Stripe PaymentIntent '{PaymentIntentId}' for checkout attempt '{AttemptId}'.", intent.Id, attempt.ItemId);

            return PaymentCancelResult.Failure(exception.Message);
        }

        record.ProviderRefundReference = refund.Id;
        record.FailureReason = refund.FailureReason;

        record.Status = refund.Status switch
        {
            "succeeded" => RefundStatus.Succeeded,
            "failed" or "canceled" => RefundStatus.Failed,
            _ => RefundStatus.Pending,
        };

        if (record.Status is RefundStatus.Succeeded or RefundStatus.Failed)
        {
            record.CompletedUtc = _clock.UtcNow;
        }

        await _refundStore.UpdateAsync(record, cancellationToken);

        return record.Status switch
        {
            RefundStatus.Succeeded => PaymentCancelResult.Success(),
            RefundStatus.Failed => PaymentCancelResult.Failure(refund.FailureReason ?? "The Stripe refund failed."),
            _ => PaymentCancelResult.Pending(),
        };
    }

    // Builds the ledger entry for a compensation refund. Compensation always returns the whole charge, so the
    // attempt's immutable tax snapshot applies in full and its captured amounts are used verbatim — the same
    // allocation a full refund through the refund service produces, without recalculating tax with today's rules.
    private PaymentRefund BuildCompensationRefund(
        PaymentIntentDetails intent,
        PaymentAttempt attempt,
        decimal grossCharged,
        string idempotencyKey)
        => new()
        {
            ItemId = IdGenerator.GenerateId(),
            SessionId = attempt.SessionId,
            ProviderKey = Key,
            OriginalAttemptId = attempt.ItemId,
            OriginalTransactionId = string.IsNullOrEmpty(attempt.TransactionId) ? intent.Id : attempt.TransactionId,
            ObligationId = attempt.ObligationId,
            Currency = attempt.Currency ?? intent.Currency,
            RefundGrossAmount = grossCharged,
            RefundTaxAmount = attempt.ConfirmedTaxAmount,
            RefundTaxableAmount = attempt.ConfirmedAmount,
            TaxLines = attempt.TaxSnapshot?.Lines is { Count: > 0 } lines ? [.. lines] : [],
            Status = RefundStatus.Requested,
            Reason = "Checkout compensation for a rolled-back payment attempt.",
            IdempotencyKey = idempotencyKey,
            GatewayMode = attempt.GatewayMode,
        };

    /// <inheritdoc/>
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

                // The refund record's idempotency key makes a retried refund return the same Stripe refund
                // instead of refunding twice.
                IdempotencyKey = context.IdempotencyKey,
            });

            return refund.Status switch
            {
                "succeeded" => PaymentRefundResult.Success(refund.Id, StripeCurrency.FromMinorUnits(refund.Amount, refund.Currency), refund.Currency, context.GatewayMode),
                "failed" or "canceled" => PaymentRefundResult.Failed(refund.Status, refund.FailureReason),
                _ => PaymentRefundResult.Pending(refund.Id, context.GatewayMode),
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to refund Stripe payment '{TransactionId}'.", context.OriginalTransactionId);

            return PaymentRefundResult.Failed("stripe_error", ex.Message);
        }
    }
}
