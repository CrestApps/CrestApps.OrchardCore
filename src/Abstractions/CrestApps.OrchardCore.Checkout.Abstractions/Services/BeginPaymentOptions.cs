namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// The caller-supplied inputs for beginning payment on a checkout: which provider to use and where a hosted
/// provider should return the customer.
/// </summary>
public sealed class BeginPaymentOptions
{
    /// <summary>
    /// Gets or sets the key of the payment provider the customer chose.
    /// </summary>
    public string ProviderKey { get; set; }

    /// <summary>
    /// Gets or sets the absolute URL a hosted provider returns the customer to after a successful payment.
    /// </summary>
    public string ReturnUrl { get; set; }

    /// <summary>
    /// Gets or sets the absolute URL a hosted provider returns the customer to when they cancel.
    /// </summary>
    public string CancelUrl { get; set; }

    /// <summary>
    /// Gets or sets values the provider's own client script collected before payment began, for example a
    /// tokenized payment method.
    /// </summary>
    /// <remarks>
    /// This exists because some providers cannot start without something only the browser can produce: a
    /// recurring agreement usually needs a reusable payment method, and tokenizing the card in the customer's
    /// browser is exactly what keeps the card details out of this application. The dictionary is opaque to the
    /// checkout — only the provider that asked for a value interprets it.
    /// </remarks>
    public IReadOnlyDictionary<string, string> ProviderData { get; set; }

    /// <summary>
    /// Gets or sets the network key of the client beginning the payment, for the card-testing protection. The payment
    /// endpoints set it; a payment begun without a browser, such as a staff charge, leaves it empty.
    /// </summary>
    public string ClientNetworkKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="ClientNetworkKey"/> is the private address of a proxy that every
    /// buyer shares, because the request still carried <c>X-Forwarded-For</c> and came from a loopback or private address
    /// (<c>ClientNetworkKey.IsUnappliedPrivateProxy</c>). It is kept on the checkout with the key, and the card-testing
    /// protection then doesn't count or block declines per network.
    /// </summary>
    public bool ClientNetworkIsProxy { get; set; }

    /// <summary>
    /// Gets or sets a stable key of the caller's own for this charge, such as a balance and its attempt number. When
    /// set, the provider's idempotency key is derived from it instead of from the checkout, so two checkouts started
    /// for the same charge (a double click, a click while a background task runs) collapse into one charge at the
    /// provider.
    /// </summary>
    public string IdempotencyKey { get; set; }
}
