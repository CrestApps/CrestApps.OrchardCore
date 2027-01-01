namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// What the client needs in order to finish a payment the engine has begun.
/// </summary>
/// <remarks>
/// A checkout can owe money for several obligations at once (an up-front fee plus one or more recurring
/// intervals), and a provider may need the customer to act on more than one of them. The outcome therefore
/// carries one <see cref="PaymentBeginStep"/> per obligation rather than a single client secret, so a client
/// can confirm each in turn instead of the framework silently settling only the first.
/// </remarks>
public sealed class PaymentBeginOutcome
{
    /// <summary>
    /// Gets or sets a value indicating whether every obligation was begun successfully.
    /// </summary>
    public bool Succeeded { get; set; }

    /// <summary>
    /// Gets or sets the error shown to the customer when <see cref="Succeeded"/> is <see langword="false"/>.
    /// </summary>
    public string ErrorMessage { get; set; }

    /// <summary>
    /// Gets or sets the explanation the payment provider gave when it refused to begin the payment, for
    /// example why a card was declined. <see cref="ErrorMessage"/> stays generic for a customer-facing page;
    /// this is what an operator, or the record of a scheduled charge, needs.
    /// </summary>
    public string ProviderErrorMessage { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the provider reached the gateway and the payment was refused,
    /// rather than the payment never having been started.
    /// </summary>
    public bool Declined { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a charge made without the payer present was refused because the card's
    /// bank asked the cardholder to approve it (<see cref="PaymentBeginResult.RequiresAuthentication"/>). Such a
    /// payment can only be taken with the payer present.
    /// </summary>
    public bool RequiresAuthentication { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the payment was refused because what the checkout costs changed,
    /// such as a promotion code that ran out, so the buyer has to see the new total before paying.
    /// </summary>
    public bool InvoiceChanged { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the payment was refused because this checkout can't take one any more, whatever
    /// the payer does, such as one that bills another currency than its order is in now. A client that starts checkouts itself
    /// closes it and starts a new one.
    /// </summary>
    public bool RequiresNewCheckout { get; set; }

    /// <summary>
    /// Gets or sets the brand of the card the provider charged or tried to charge
    /// (<see cref="PaymentBeginResult.CardBrand"/>), when it said.
    /// </summary>
    public string CardBrand { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a charge was sent and it isn't known whether it was taken
    /// (<see cref="PaymentBeginResult.OutcomeUnknown"/>). The checkout stays open and must not be canceled or replaced by
    /// another one: the payment is looked up, or repeated with the same idempotency key, until the provider answers.
    /// </summary>
    public bool OutcomeUnknown { get; set; }

    /// <summary>
    /// Gets or sets what can be done about a refused payment (<see cref="PaymentBeginResult.FailureKind"/>), when the
    /// provider said.
    /// </summary>
    public string FailureKind { get; set; }

    /// <summary>
    /// Gets the per-obligation steps the client must complete.
    /// </summary>
    public IList<PaymentBeginStep> Steps { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether any step still needs the customer to act (for example confirming a
    /// card or completing a Strong Customer Authentication challenge). When this is <see langword="false"/>
    /// the client can go straight to completing the checkout.
    /// </summary>
    public bool RequiresAction
        => Steps.Any(step => step.RequiresAction);

    /// <summary>
    /// Creates a failed outcome.
    /// </summary>
    /// <param name="errorMessage">The error to show the customer.</param>
    public static PaymentBeginOutcome Failure(string errorMessage)
        => new() { Succeeded = false, ErrorMessage = errorMessage };
}

/// <summary>
/// One obligation the client must complete with the provider.
/// </summary>
public sealed class PaymentBeginStep
{
    /// <summary>
    /// Gets or sets the obligation this step settles.
    /// </summary>
    public string ObligationId { get; set; }

    /// <summary>
    /// Gets or sets the durable attempt backing the step, so a client callback can be correlated to the
    /// ledger entry it belongs to.
    /// </summary>
    public string AttemptId { get; set; }

    /// <summary>
    /// Gets or sets the client secret or token an embedded provider needs to confirm the payment.
    /// </summary>
    public string ClientSecret { get; set; }

    /// <summary>
    /// Gets or sets the absolute URL a hosted provider requires the customer to be redirected to.
    /// </summary>
    public string RedirectUrl { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the customer must act before this obligation can settle.
    /// </summary>
    public bool RequiresAction { get; set; }
}
