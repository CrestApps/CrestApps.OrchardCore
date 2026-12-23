using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Tests.Transactions.LatePayments;

/// <summary>
/// A payment provider as slow and unreliable as a real one can be: it settles in days, it can lose its answer after it took
/// the money, and its search doesn't find a new payment for a while. It keeps one charge per idempotency key, as real
/// gateways do, so <see cref="Charges"/> says how often money was really taken.
/// </summary>
internal sealed class SlowPaymentProvider : ICheckoutPaymentProvider
{
    public const string ProviderKey = "slow";

    public string Key => ProviderKey;

    public string DisplayName => "Slow";

    public PaymentProviderCapabilities Capabilities { get; } = new()
    {
        SupportsOneTimePayments = true,
        SupportsSavedPaymentMethods = true,
        SupportsEmbeddedElements = true,
    };

    /// <summary>
    /// Gets the charges made, by idempotency key.
    /// </summary>
    public Dictionary<string, Charge> Charges { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the idempotency key of every request to charge, in order.
    /// </summary>
    public List<string> Requests { get; } = [];

    /// <summary>
    /// Gets the payment method of every request to charge, in order.
    /// </summary>
    public List<string> PaymentMethods { get; } = [];

    /// <summary>
    /// Gets or sets how the connection behaves for the next requests.
    /// </summary>
    public Connection Connection { get; set; }

    /// <summary>
    /// Gets or sets what a new charge starts as.
    /// </summary>
    public ChargeState Accepts { get; set; } = ChargeState.Cleared;

    /// <summary>
    /// Gets or sets whether the search finds a charge the site has no reference of.
    /// </summary>
    public bool SearchFinds { get; set; }

    /// <summary>
    /// Gets or sets whether the provider can't be asked about a charge, as when its search is down.
    /// </summary>
    public bool CannotLookUp { get; set; }

    /// <summary>
    /// Gets or sets whether a payment the payer opened in their browser can't be canceled.
    /// </summary>
    public bool CannotClose { get; set; }

    /// <summary>
    /// Gets or sets whether requests are refused before the provider looks at their idempotency key, as for a wrong
    /// parameter.
    /// </summary>
    public bool RefusesRequests { get; set; }

    /// <summary>
    /// Gets the attempts whose payments were closed without giving anything back.
    /// </summary>
    public List<string> Closed { get; } = [];

    /// <summary>
    /// Gets or sets what runs while the provider is being asked for a charge, before it answers.
    /// </summary>
    public Func<BeginPaymentContext, Task> WhileCharging { get; set; }

    public Charge Only => Assert.Single(Charges.Values);

    public async Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
    {
        if (!CheckoutPaymentDataKeys.IsSet(context.ProviderData, CheckoutPaymentDataKeys.OffSession))
        {
            // The payer pays in their browser: nothing is taken until they do.
            return PaymentBeginResult.Success("open_" + context.Attempt.ItemId);
        }

        var key = context.Attempt.IdempotencyKey;

        Requests.Add(key);
        PaymentMethods.Add(CheckoutPaymentDataKeys.GetValue(context.ProviderData, CheckoutPaymentDataKeys.SavedPaymentMethodReference));

        if (Connection == Connection.LostBeforeTheProvider)
        {
            throw new HttpRequestException("The request never arrived.");
        }

        if (RefusesRequests)
        {
            var refused = PaymentBeginResult.Decline("The request isn't valid.");
            refused.RefusedBeforeCharging = true;

            return refused;
        }

        if (!Charges.TryGetValue(key, out var charge))
        {
            charge = new Charge
            {
                Reference = "charge_" + (Charges.Count + 1),
                State = Accepts,
                Amount = context.Attempt.ExpectedAmount,
                TaxAmount = context.Attempt.ExpectedTaxAmount,
                Currency = context.Attempt.Currency,
            };

            Charges[key] = charge;
        }

        if (WhileCharging is not null)
        {
            await WhileCharging(context);
        }

        if (Connection == Connection.LostAfterTheCharge)
        {
            throw new HttpRequestException("The answer never arrived.");
        }

        if (Connection == Connection.TimesOutAfterTheCharge)
        {
            throw TimedOut();
        }

        return charge.State == ChargeState.Declined
            ? PaymentBeginResult.Decline("Insufficient funds.", charge.Reference)
            : PaymentBeginResult.Success(charge.Reference);
    }

    public Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
    {
        if (Connection == Connection.TimesOutAfterTheCharge)
        {
            throw TimedOut();
        }

        var charge = CannotLookUp ? null : Find(context.Attempt.ProviderReference, context.Attempt.IdempotencyKey);

        if (charge is null)
        {
            return Task.FromResult(new PaymentVerificationResult { Status = PaymentStatus.Unknown, CouldNotCheck = CannotLookUp });
        }

        // As Stripe: a payment made in a browser may still be finished there, whatever it looks like now, so only a charge the
        // site made by itself is said to be settling or refused.
        if (!context.Attempt.IsOffSession && charge.State is (ChargeState.Settling or ChargeState.Declined or ChargeState.Failed))
        {
            return Task.FromResult(new PaymentVerificationResult { Status = PaymentStatus.Unknown });
        }

        return Task.FromResult(charge.ToVerification());
    }

    public Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
    {
        if (context.VoidOnly && (CannotClose || Find(context.Attempt.ProviderReference, context.Attempt.IdempotencyKey) is not null))
        {
            return Task.FromResult(PaymentCancelResult.Pending());
        }

        Closed.Add(context.Attempt.ItemId);

        // As Stripe's did: a charge the search doesn't find is taken for one that was never made.
        if (Find(context.Attempt.ProviderReference, context.Attempt.IdempotencyKey) is { } charge)
        {
            charge.State = ChargeState.Refunded;
        }

        return Task.FromResult(PaymentCancelResult.Success());
    }

    /// <summary>
    /// The payer finishes, in their browser, the payment an attempt opened.
    /// </summary>
    public void PayInBrowser(PaymentAttempt attempt)
        => Charges[attempt.IdempotencyKey] = new Charge
        {
            Reference = attempt.ProviderReference,
            State = ChargeState.Cleared,
            Amount = attempt.ExpectedAmount,
            TaxAmount = attempt.ExpectedTaxAmount,
            Currency = attempt.Currency,
        };

    // As HttpClient: a request that times out is canceled, though the caller canceled nothing.
    private static TaskCanceledException TimedOut()
        => new("The request timed out.", new TimeoutException());

    private Charge Find(string reference, string idempotencyKey)
        => !string.IsNullOrEmpty(reference)
            ? Charges.Values.FirstOrDefault(charge => charge.Reference == reference)
            : SearchFinds ? Charges.GetValueOrDefault(idempotencyKey) : null;

    internal sealed class Charge
    {
        public string Reference { get; init; }

        public ChargeState State { get; set; }

        public decimal Amount { get; init; }

        public decimal TaxAmount { get; init; }

        public string Currency { get; init; }

        public string FailureKind { get; set; }

        public string FailureReason { get; set; }

        public PaymentVerificationResult ToVerification()
            => new()
            {
                Status = State switch
                {
                    ChargeState.Settling => PaymentStatus.Processing,
                    ChargeState.Cleared => PaymentStatus.Succeeded,
                    _ => PaymentStatus.Failed,
                },
                ReportsAuthoritativeAmount = true,
                TransactionId = Reference,
                Amount = Amount,
                TaxAmount = TaxAmount,
                Currency = Currency,
                GatewayMode = GatewayMode.Testing,
                FailureKind = FailureKind,
                FailureReason = FailureReason,
            };
    }
}

internal enum ChargeState
{
    Settling,
    Cleared,
    Declined,
    Failed,
    Refunded,
}

internal enum Connection
{
    Works,
    LostBeforeTheProvider,
    LostAfterTheCharge,
    TimesOutAfterTheCharge,
}
