using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// Stripe's test mode as a payment method of its own, beside the live one. Staff who may use test payment providers pay with
/// it at the checkout customers use, while customers keep paying with real cards. A payment made with it keeps
/// <see cref="StripeConstants.TestProcessorKey"/>, so it is verified, canceled and refunded with the test keys, also after
/// the site's mode changed.
/// </summary>
public sealed class StripeTestCheckoutPaymentProvider :
    ICheckoutPaymentProvider,
    ICheckoutPaymentProviderAvailability,
    ICheckoutPaymentProviderDescription,
    ICheckoutPaymentRefundProvider,
    ICheckoutRecurringPaymentProvider
{
    private readonly StripeTestGateway _gateway;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StripeTestCheckoutPaymentProvider"/> class.
    /// </summary>
    /// <param name="gateway">The Stripe services that use the test keys.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StripeTestCheckoutPaymentProvider(
        StripeTestGateway gateway,
        IStringLocalizer<StripeTestCheckoutPaymentProvider> stringLocalizer)
    {
        _gateway = gateway;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Key
        => StripeConstants.TestProcessorKey;

    /// <inheritdoc/>
    public string DisplayName
        => S["Test card (Stripe test mode)"];

    /// <inheritdoc/>
    public string Description
        => S["Only staff see this. It completes the checkout with a Stripe test card, and no real payment is taken."];

    /// <inheritdoc/>
    public PaymentProviderCapabilities Capabilities { get; } = new()
    {
        GatewayMode = GatewayMode.Testing,
        RequiresTestPaymentAccess = true,
        SupportsOneTimePayments = true,
        SupportsRecurringPayments = true,
        SupportsEmbeddedElements = true,
        SupportsCombinedOneTimeAndRecurring = true,
        SupportsRefunds = true,

        // A test card kept for automatic payments would become a way to pay a real debt with no money, without anyone
        // there to see it.
        SupportsSavedPaymentMethods = false,

        // No stolen card can be tried in test mode, and a tester's declines must not stop real customers' payments.
        IsCardNotPresent = false,
    };

    /// <inheritdoc/>
    public Task<bool> IsAvailableAsync(ICheckoutFlowSession session, CancellationToken cancellationToken = default)
        => Task.FromResult(_gateway.IsOffered);

    /// <inheritdoc/>
    public Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
        => _gateway.Providers.Payments.BeginAsync(context, cancellationToken);

    /// <inheritdoc/>
    public Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
        => _gateway.Providers.Payments.VerifyAsync(context, cancellationToken);

    /// <inheritdoc/>
    public Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
        => _gateway.Providers.Payments.CancelAsync(context, cancellationToken);

    /// <inheritdoc/>
    public Task<PaymentRefundResult> RefundAsync(RefundPaymentContext context, CancellationToken cancellationToken = default)
        => _gateway.Providers.Payments.RefundAsync(context, cancellationToken);

    /// <inheritdoc/>
    public Task<PaymentBeginResult> BeginRecurringAsync(BeginRecurringPaymentContext context, CancellationToken cancellationToken = default)
        => _gateway.Providers.RecurringPayments.BeginRecurringAsync(context, cancellationToken);

    /// <inheritdoc/>
    public Task<RecurringCancelResult> CancelRecurringAsync(CancelRecurringPaymentContext context, CancellationToken cancellationToken = default)
        => _gateway.Providers.RecurringPayments.CancelRecurringAsync(context, cancellationToken);

    /// <inheritdoc/>
    public Task<RecurringPauseResult> PauseRecurringAsync(PauseRecurringPaymentContext context, CancellationToken cancellationToken = default)
        => _gateway.Providers.RecurringPayments.PauseRecurringAsync(context, cancellationToken);

    /// <inheritdoc/>
    public Task<RecurringUpdateResult> UpdateRecurringAsync(UpdateRecurringPaymentContext context, CancellationToken cancellationToken = default)
        => _gateway.Providers.RecurringPayments.UpdateRecurringAsync(context, cancellationToken);
}
