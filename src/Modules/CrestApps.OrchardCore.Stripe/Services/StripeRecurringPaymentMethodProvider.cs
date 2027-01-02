using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// Lets the customer of a Stripe subscription give it another card. They type it on Stripe's own page, so it never reaches
/// this site, and an unpaid invoice is tried again with it.
/// </summary>
/// <remarks>
/// The card is kept on the customer the subscription bills, whoever opened the page: Stripe refuses one that belongs to
/// another customer. The setup's identifier comes back through the browser, so it is only trusted after Stripe says it was
/// begun for the same subscription.
/// </remarks>
public sealed class StripeRecurringPaymentMethodProvider : ICheckoutRecurringPaymentMethodProvider
{
    /// <summary>
    /// The metadata key that holds the subscription a setup was begun for.
    /// </summary>
    public const string SubscriptionIdMetadataKey = "subscription_id";

    private readonly IStripeSubscriptionService _subscriptions;
    private readonly IStripePaymentMethodSetupService _setups;
    private readonly IOptionsMonitor<StripeOptions> _options;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StripeRecurringPaymentMethodProvider"/> class.
    /// </summary>
    /// <param name="subscriptions">The Stripe subscription service.</param>
    /// <param name="setups">The service that begins and reads setups at Stripe.</param>
    /// <param name="options">The Stripe options, which say whether Stripe is configured.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StripeRecurringPaymentMethodProvider(
        IStripeSubscriptionService subscriptions,
        IStripePaymentMethodSetupService setups,
        IOptionsMonitor<StripeOptions> options,
        ILogger<StripeRecurringPaymentMethodProvider> logger,
        IStringLocalizer<StripeRecurringPaymentMethodProvider> stringLocalizer)
    {
        _subscriptions = subscriptions;
        _setups = setups;
        _options = options;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Key => StripeConstants.ProcessorKey;

    /// <inheritdoc/>
    public async Task<RecurringPaymentMethodResult> BeginPaymentMethodChangeAsync(RecurringPaymentMethodContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(context.ProviderSubscriptionId);
        ArgumentException.ThrowIfNullOrEmpty(context.ReturnUrl);

        if (!_options.CurrentValue.IsConfigured)
        {
            return RecurringPaymentMethodResult.Failure(S["Card payments are not set up on this site yet."]);
        }

        try
        {
            var subscription = await _subscriptions.GetAsync(context.ProviderSubscriptionId);

            if (string.IsNullOrEmpty(subscription?.CustomerId) || IsOver(subscription))
            {
                return RecurringPaymentMethodResult.Failure(S["This subscription has ended, so its card can't be changed."]);
            }

            var setup = await _setups.CreateAsync(new CreatePaymentMethodSetupRequest
            {
                CustomerId = subscription.CustomerId,

                // Stripe replaces the placeholder, which must reach it with its braces as they are.
                SuccessUrl = context.ReturnUrl + (context.ReturnUrl.Contains('?', StringComparison.Ordinal) ? '&' : '?') + StripePaymentMethodSetupProvider.SetupIdDataKey + "={CHECKOUT_SESSION_ID}",
                CancelUrl = context.CancelUrl,
                Metadata = new Dictionary<string, string>
                {
                    [SubscriptionIdMetadataKey] = context.ProviderSubscriptionId,
                },
            });

            return string.IsNullOrEmpty(setup?.Url)
                ? RecurringPaymentMethodResult.Failure(S["Stripe did not answer. Try again in a moment."])
                : RecurringPaymentMethodResult.Redirect(setup.Url);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Stripe could not begin changing the card of subscription '{SubscriptionId}'.", context.ProviderSubscriptionId);

            return RecurringPaymentMethodResult.Failure(S["Stripe did not answer. Try again in a moment."]);
        }
    }

    /// <inheritdoc/>
    public async Task<RecurringPaymentMethodResult> CompletePaymentMethodChangeAsync(RecurringPaymentMethodContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(context.ProviderSubscriptionId);

        if (!context.ProviderData.TryGetValue(StripePaymentMethodSetupProvider.SetupIdDataKey, out var setupId) || string.IsNullOrEmpty(setupId))
        {
            return RecurringPaymentMethodResult.Failure(S["Stripe kept no card. Add it again."]);
        }

        try
        {
            var setup = await _setups.RetrieveAsync(setupId);

            if (setup?.Metadata is null ||
                !setup.Metadata.TryGetValue(SubscriptionIdMetadataKey, out var subscriptionId) ||
                !string.Equals(subscriptionId, context.ProviderSubscriptionId, StringComparison.Ordinal))
            {
                _logger.LogWarning("A return from Stripe named a setup that was not begun for this subscription, so its card was not changed.");

                return RecurringPaymentMethodResult.Failure(S["Stripe kept no card. Add it again."]);
            }

            if (!setup.IsComplete || string.IsNullOrEmpty(setup.PaymentMethodId))
            {
                return RecurringPaymentMethodResult.Failure(S["Stripe kept no card. Add it again."]);
            }

            var change = await _subscriptions.ChangePaymentMethodAsync(new ChangeSubscriptionPaymentMethodRequest
            {
                SubscriptionId = context.ProviderSubscriptionId,
                PaymentMethodId = setup.PaymentMethodId,
            }, cancellationToken);

            if (change.PaymentFailed)
            {
                return RecurringPaymentMethodResult.Changed(paymentError: S["The payment that is due did not go through with this card."], paymentUrl: change.InvoiceUrl);
            }

            return RecurringPaymentMethodResult.Changed(string.IsNullOrEmpty(change.PaidInvoiceId)
                ? null
                : new RecurringCyclePayment(change.PeriodStartUtc, change.PeriodEndUtc, change.AmountPaid, change.PaidInvoiceId));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The card of subscription '{SubscriptionId}' could not be changed at Stripe.", context.ProviderSubscriptionId);

            return RecurringPaymentMethodResult.Failure(S["Stripe did not answer. Try again in a moment."]);
        }
    }

    private static bool IsOver(SubscriptionDetails subscription)
        => subscription.Status is "canceled" or "incomplete_expired";
}
