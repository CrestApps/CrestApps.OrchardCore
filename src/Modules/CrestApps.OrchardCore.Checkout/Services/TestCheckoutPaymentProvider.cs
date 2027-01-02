using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// A payment provider for development and automated tests. It confirms every payment at once and moves no money,
/// so a whole checkout, refund, installment plan or subscription can be exercised end to end without gateway keys
/// or a browser that can drive a card form.
/// </summary>
/// <remarks>
/// <para>
/// It behaves like a real gateway in every way the checkout can observe: begin returns a provider reference,
/// verification reports the amount it "charged" as authoritative so the checkout cross-checks it, refunds return a
/// refund reference, and a payment begun with <see cref="CheckoutPaymentDataKeys.SavePaymentMethod"/> keeps a
/// payment method that can be charged again off-session. That is what makes it worth testing against: a flow that
/// works with it uses the same contracts, ledgers and checks as one that works with Stripe.
/// </para>
/// <para>
/// The last two digits of the amount an obligation charges, in the currency's smallest unit, choose an outcome,
/// the way gateway test cards do: <see cref="DeclinedCents"/> is declined, <see cref="PendingCents"/> stays
/// pending until it is <see cref="PendingSettlementDelay"/> old, so the reconciliation sweep settles it, and
/// <see cref="RequiresAuthenticationCents"/> charged to a saved payment method without the payer present is refused
/// because the cardholder would have to approve it.
/// </para>
/// <para>
/// A saved payment method charged without the payer present can also behave like a bank debit:
/// <see cref="ProcessingCents"/> is being processed until it is <see cref="PendingSettlementDelay"/> old and then clears,
/// <see cref="ProcessingFailedCents"/> is processed as long and then fails because the account can't be charged,
/// <see cref="ReturnedCents"/> clears at once and is returned by the bank later
/// (<see cref="CrestApps.OrchardCore.Checkout.Tasks.TestPaymentReturnBackgroundTask"/>), and <see cref="UnansweredCents"/> is never answered.
/// </para>
/// </remarks>
public sealed class TestCheckoutPaymentProvider :
    ICheckoutPaymentProvider,
    ICheckoutPaymentRefundProvider,
    ICheckoutSavedPaymentMethodProvider,
    ICheckoutPaymentMethodSetupProvider,
    ICheckoutRecurringPaymentProvider
{
    /// <summary>
    /// The stable key of the test payment provider.
    /// </summary>
    public const string ProviderKey = "test";

    /// <summary>
    /// The last two digits, in the currency's smallest unit, of an amount the test provider declines.
    /// </summary>
    public const int DeclinedCents = 2;

    /// <summary>
    /// The test credential an AI agent brings that pays (unless the amount says otherwise).
    /// </summary>
    public const string SuccessCredential = "tok_test_success";

    /// <summary>
    /// The test credential an AI agent brings that is declined.
    /// </summary>
    public const string DeclinedCredential = "tok_test_decline";

    /// <summary>
    /// The test credential an AI agent brings whose bank asks the buyer to approve the payment.
    /// </summary>
    public const string AuthenticationRequiredCredential = "tok_test_3ds";

    /// <summary>
    /// The card brand the test provider reports for <see cref="AuthenticationRequiredCredential"/>, so a caller can pick
    /// a 3-D Secure directory server for it.
    /// </summary>
    public const string TestCardBrand = "visa";

    /// <summary>
    /// The last two digits, in the currency's smallest unit, of an amount the test provider leaves pending.
    /// </summary>
    public const int PendingCents = 5;

    /// <summary>
    /// The last two digits, in the currency's smallest unit, of an amount the test provider refuses to charge to a
    /// saved payment method without the payer present, because the card's bank "asks the cardholder to approve it".
    /// A payment the payer makes themselves with such an amount is approved as usual.
    /// </summary>
    public const int RequiresAuthenticationCents = 3;

    /// <summary>
    /// The last two digits, in the currency's smallest unit, of an amount charged to a saved payment method that is being
    /// processed for <see cref="PendingSettlementDelay"/> and then clears, as a bank debit does over days.
    /// </summary>
    public const int ProcessingCents = 6;

    /// <summary>
    /// The last two digits, in the currency's smallest unit, of an amount charged to a saved payment method that clears and
    /// is returned by the payer's bank afterwards.
    /// </summary>
    public const int ReturnedCents = 7;

    /// <summary>
    /// The last two digits, in the currency's smallest unit, of an amount charged to a saved payment method that the test
    /// provider never answers, as a gateway that times out would.
    /// </summary>
    public const int UnansweredCents = 8;

    /// <summary>
    /// The last two digits, in the currency's smallest unit, of an amount charged to a saved payment method that is being
    /// processed for <see cref="PendingSettlementDelay"/> and then fails, because the account it charges can't be used.
    /// </summary>
    public const int ProcessingFailedCents = 9;

    /// <summary>
    /// How long a payment with <see cref="PendingCents"/> stays pending after it was begun. It matches the age at
    /// which the reconciliation sweep picks a pending attempt up, so the browser gives up waiting and the sweep
    /// is what completes the checkout.
    /// </summary>
    public static readonly TimeSpan PendingSettlementDelay = TimeSpan.FromMinutes(2);

    private const string PaymentReferencePrefix = "test_pay_";
    private const string SavedPaymentReferencePrefix = "test_save_";
    private const string SubscriptionReferencePrefix = "test_sub_";
    private const string RefundReferencePrefix = "test_re_";
    private const string CustomerReferencePrefix = "test_cus_";
    private const string PaymentMethodReferencePrefix = "test_pm_";

    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TestCheckoutPaymentProvider"/> class.
    /// </summary>
    /// <param name="clock">The clock used to age pending payments and to date the saved payment method.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TestCheckoutPaymentProvider(
        IClock clock,
        IStringLocalizer<TestCheckoutPaymentProvider> stringLocalizer)
    {
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Key => ProviderKey;

    /// <inheritdoc/>
    public string DisplayName => S["Test payment"];

    /// <inheritdoc/>
    public PaymentProviderCapabilities Capabilities { get; } = new()
    {
        SupportsOneTimePayments = true,
        SupportsRecurringPayments = true,
        SupportsHostedCheckout = false,

        // Its panel is shown on the page and needs no input. Claiming in-page collection is what lets the screens
        // that only offer in-page methods, such as an installment plan's down payment, offer it too.
        SupportsEmbeddedElements = true,

        // It stands in for a gateway that takes a card online, so its declines count toward the card-testing protection
        // and a store can try that protection without a real gateway.
        IsCardNotPresent = true,
        SupportsCombinedOneTimeAndRecurring = true,
        CollectsTaxDynamically = false,
        SupportsRefunds = true,
        SupportsSavedPaymentMethods = true,

        // It stands in for a gateway that collects money now, so it can pay off an existing balance.
        DefersPayment = false,

        // It takes the test credentials an AI agent brings in a sandbox.
        AcceptsDelegatedCredentials = true,

        // A 3-D Secure result for the credential whose bank asks the buyer to approve the payment settles it, as a
        // gateway that imports an outside authentication would.
        AcceptsExternalAuthentication = true,
    };

    /// <inheritdoc/>
    public Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Attempt);

        var attempt = context.Attempt;

        if (CheckoutPaymentDataKeys.GetValue(context.ProviderData, CheckoutPaymentDataKeys.DelegatedCredential) is { } credential)
        {
            return Task.FromResult(BeginDelegated(context, credential));
        }

        var offSession = CheckoutPaymentDataKeys.IsSet(context.ProviderData, CheckoutPaymentDataKeys.OffSession);

        if (offSession && !IsSavedPaymentMethod(context.ProviderData))
        {
            return Task.FromResult(PaymentBeginResult.Failure(S["There is no saved test payment method to charge."]));
        }

        if (offSession && GetMagicCents(attempt) == RequiresAuthenticationCents)
        {
            return Task.FromResult(PaymentBeginResult.AuthenticationRequired(
                S["The test card's bank asked the cardholder to approve this payment, because the amount ends in .03."],
                PaymentReferencePrefix + IdGenerator.GenerateId()));
        }

        if (offSession && GetMagicCents(attempt) == UnansweredCents)
        {
            return Task.FromResult(PaymentBeginResult.Unresolved(S["The test provider didn't answer, because the amount ends in .08."]));
        }

        var prefix = CheckoutPaymentDataKeys.IsSet(context.ProviderData, CheckoutPaymentDataKeys.SavePaymentMethod)
            ? SavedPaymentReferencePrefix
            : PaymentReferencePrefix;

        return Task.FromResult(Begin(attempt, prefix));
    }

    /// <inheritdoc/>
    public Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Attempt);

        var attempt = context.Attempt;

        // An attempt that was created but never begun has nothing to confirm yet.
        if (string.IsNullOrEmpty(attempt.ProviderReference))
        {
            return Task.FromResult(new PaymentVerificationResult
            {
                Status = PaymentStatus.Unknown,
            });
        }

        if (GetMagicCents(attempt) == PendingCents && !IsOldEnoughToSettle(attempt))
        {
            return Task.FromResult(new PaymentVerificationResult
            {
                Status = PaymentStatus.Unknown,
                Currency = attempt.Currency,
                GatewayMode = GatewayMode.Testing,
            });
        }

        if (attempt.IsOffSession && GetMagicCents(attempt) is ProcessingCents or ProcessingFailedCents)
        {
            if (!IsOldEnoughToSettle(attempt))
            {
                return Task.FromResult(new PaymentVerificationResult
                {
                    Status = PaymentStatus.Processing,
                    Currency = attempt.Currency,
                    GatewayMode = GatewayMode.Testing,
                });
            }

            if (GetMagicCents(attempt) == ProcessingFailedCents)
            {
                return Task.FromResult(new PaymentVerificationResult
                {
                    Status = PaymentStatus.Failed,
                    TransactionId = attempt.ProviderReference,
                    Currency = attempt.Currency,
                    GatewayMode = GatewayMode.Testing,
                    FailureKind = PaymentFailureKinds.MethodInvalid,
                    FailureReason = S["The test account is closed, because the amount ends in .09."],
                });
            }
        }

        return Task.FromResult(new PaymentVerificationResult
        {
            Status = PaymentStatus.Succeeded,

            // Reported as authoritative so the checkout cross-checks the amount and currency exactly as it does
            // for a real gateway. Reporting it as a deferred provider does would skip that check, and a flow that
            // passes here could then fail against the real thing.
            ReportsAuthoritativeAmount = true,
            TransactionId = attempt.ProviderReference,
            Amount = attempt.ExpectedAmount,
            TaxAmount = attempt.ExpectedTaxAmount,
            TaxSnapshot = attempt.TaxSnapshot,
            Currency = attempt.Currency,
            GatewayMode = GatewayMode.Testing,
        });
    }

    /// <inheritdoc/>
    public Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
        // A test payment that was begun is paid, or will be by itself.
        => Task.FromResult(context?.Attempt?.IsInFlight() == true || (context?.VoidOnly == true && !string.IsNullOrEmpty(context.Attempt?.ProviderReference))
            ? PaymentCancelResult.Pending()
            : PaymentCancelResult.Success());

    /// <inheritdoc/>
    public Task<PaymentRefundResult> RefundAsync(RefundPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(context.OriginalTransactionId);

        // The reference is derived from the idempotency key, so a retried refund returns the same refund rather
        // than a second one, as a gateway honoring the key would.
        var reference = string.IsNullOrEmpty(context.IdempotencyKey)
            ? RefundReferencePrefix + IdGenerator.GenerateId()
            : RefundReferencePrefix + context.IdempotencyKey;

        return Task.FromResult(PaymentRefundResult.Success(reference, context.Amount, context.Currency, GatewayMode.Testing));
    }

    /// <inheritdoc/>
    public Task<SavedPaymentMethod> GetSavedPaymentMethodAsync(PaymentAttempt attempt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attempt);

        // Only a payment begun with the request to keep its payment method left one behind.
        if (string.IsNullOrEmpty(attempt.ProviderReference) ||
            !attempt.ProviderReference.StartsWith(SavedPaymentReferencePrefix, StringComparison.Ordinal))
        {
            return Task.FromResult<SavedPaymentMethod>(null);
        }

        return Task.FromResult(new SavedPaymentMethod
        {
            ProviderKey = Key,
            CustomerReference = CustomerReferencePrefix + attempt.SessionId,
            PaymentMethodReference = PaymentMethodReferencePrefix + attempt.ItemId,
            Brand = "test",
            Last4 = "4242",
            ExpirationMonth = 12,
            ExpirationYear = _clock.UtcNow.Year + 5,
        });
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The test provider keeps a test payment method at once, with no page to finish at, and it can be charged
    /// without anyone present like one a checkout kept.
    /// </remarks>
    public Task<PaymentMethodSetupResult> BeginSetupAsync(PaymentMethodSetupContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Owner.IsEmpty)
        {
            return Task.FromResult(PaymentMethodSetupResult.Failure(S["There is no one to keep the test payment method for."]));
        }

        var id = IdGenerator.GenerateId();

        return Task.FromResult(PaymentMethodSetupResult.Kept(new SavedPaymentMethod
        {
            ProviderKey = Key,
            CustomerReference = CustomerReferencePrefix + context.Owner.Id,
            PaymentMethodReference = PaymentMethodReferencePrefix + id,
            Brand = "test",
            Last4 = "4242",
            ExpirationMonth = 12,
            ExpirationYear = _clock.UtcNow.Year + 5,
        }));
    }

    /// <inheritdoc/>
    public Task<PaymentMethodSetupResult> CompleteSetupAsync(PaymentMethodSetupContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(PaymentMethodSetupResult.Failure(S["The test provider keeps a payment method at once; there is no setup to finish."]));

    /// <inheritdoc/>
    public Task<PaymentBeginResult> BeginRecurringAsync(BeginRecurringPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Attempt);

        return Task.FromResult(Begin(context.Attempt, SubscriptionReferencePrefix));
    }

    /// <inheritdoc/>
    public Task<RecurringCancelResult> CancelRecurringAsync(CancelRecurringPaymentContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(RecurringCancelResult.Success());

    /// <inheritdoc/>
    public Task<RecurringPauseResult> PauseRecurringAsync(PauseRecurringPaymentContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(RecurringPauseResult.Success());

    /// <inheritdoc/>
    public Task<RecurringUpdateResult> UpdateRecurringAsync(UpdateRecurringPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // An amount that ends in .02 is declined here too, when the change has to be paid at once.
        return Task.FromResult(context.RequiresPayment && Math.Abs(Money.ToMinorUnits(context.Amount, context.Currency)) % 100 == DeclinedCents
            ? new RecurringUpdateResult { IsPaymentRefused = true, ErrorMessage = S["The test payment was declined, because the amount ends in .02."] }
            : RecurringUpdateResult.Success());
    }

    // Begins one obligation. A resumed attempt keeps the reference it was given the first time, so retrying a begin
    // never turns one payment into two.
    private PaymentBeginResult BeginDelegated(BeginPaymentContext context, string credential)
    {
        if (!string.Equals(CheckoutPaymentDataKeys.GetValue(context.ProviderData, CheckoutPaymentDataKeys.DelegatedCredentialType), DelegatedCredentialTypes.Test, StringComparison.Ordinal))
        {
            return PaymentBeginResult.Failure(S["The test payment provider only takes test credentials."]);
        }

        return credential switch
        {
            DeclinedCredential => PaymentBeginResult.Decline(S["The test credential was declined."], PaymentReferencePrefix + IdGenerator.GenerateId()),
            AuthenticationRequiredCredential => BeginAuthenticated(context),
            SuccessCredential => Begin(context.Attempt, PaymentReferencePrefix),
            _ => PaymentBeginResult.Decline(S["The test credential isn't one the test payment provider knows."]),
        };
    }

    // The credential whose bank asks the buyer to approve the payment: without a 3-D Secure result it is refused as
    // needing the cardholder, a result that lets the payment go ahead pays, and any other outcome is declined.
    private PaymentBeginResult BeginAuthenticated(BeginPaymentContext context)
    {
        var authentication = ThreeDSecureResult.From(context.ProviderData);

        if (authentication is null)
        {
            var refused = PaymentBeginResult.AuthenticationRequired(
                S["The test card's bank asked the cardholder to approve this payment."],
                PaymentReferencePrefix + IdGenerator.GenerateId());

            refused.CardBrand = TestCardBrand;

            return refused;
        }

        if (authentication.GetInvalidMember() is not null)
        {
            return PaymentBeginResult.Failure(S["The 3-D Secure result isn't complete or valid."]);
        }

        if (!authentication.AllowsPayment)
        {
            return PaymentBeginResult.Decline(S["The test card's bank didn't authenticate the cardholder ({0}).", authentication.Outcome], PaymentReferencePrefix + IdGenerator.GenerateId());
        }

        var result = Begin(context.Attempt, PaymentReferencePrefix);

        result.CardBrand = TestCardBrand;

        return result;
    }

    private PaymentBeginResult Begin(PaymentAttempt attempt, string prefix)
    {
        var reference = string.IsNullOrEmpty(attempt.ProviderReference)
            ? prefix + IdGenerator.GenerateId()
            : attempt.ProviderReference;

        if (GetMagicCents(attempt) == DeclinedCents)
        {
            return PaymentBeginResult.Decline(S["The test payment was declined, because the amount ends in .02."], reference);
        }

        // Nothing for the customer to do: the payment is confirmed when the checkout verifies it.
        return PaymentBeginResult.Success(reference);
    }

    /// <summary>
    /// Gets whether the payer's bank returns the payment, which happens once it is <see cref="PendingSettlementDelay"/> old.
    /// </summary>
    /// <param name="attempt">The payment.</param>
    internal bool IsReturnedByTheBank(PaymentAttempt attempt)
        => attempt is { State: PaymentAttemptState.Succeeded, IsOffSession: true } &&
            string.Equals(attempt.ProviderKey, ProviderKey, StringComparison.Ordinal) &&
            GetMagicCents(attempt) == ReturnedCents &&
            IsOldEnoughToSettle(attempt);

    private bool IsOldEnoughToSettle(PaymentAttempt attempt)
        => attempt.CreatedUtc == default || _clock.UtcNow - attempt.CreatedUtc >= PendingSettlementDelay;

    // The last two digits of what the obligation charges, tax included, in the currency's smallest unit. That is the
    // amount a tester reads on the page, so it is the one that chooses the outcome.
    private static long GetMagicCents(PaymentAttempt attempt)
        => Math.Abs(Money.ToMinorUnits(attempt.ExpectedAmount + attempt.ExpectedTaxAmount, attempt.Currency)) % 100;

    private static bool IsSavedPaymentMethod(IReadOnlyDictionary<string, string> providerData)
        => providerData.TryGetValue(CheckoutPaymentDataKeys.SavedCustomerReference, out var customer) &&
            providerData.TryGetValue(CheckoutPaymentDataKeys.SavedPaymentMethodReference, out var paymentMethod) &&
            customer is not null &&
            paymentMethod is not null &&
            customer.StartsWith(CustomerReferencePrefix, StringComparison.Ordinal) &&
            paymentMethod.StartsWith(PaymentMethodReferencePrefix, StringComparison.Ordinal);
}
