using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Lets a subscriber change the card of one subscription from a signed link, and tries an unpaid renewal again with it. The
/// link signs nobody in and names one subscription, so whoever has it can only pay for that one.
/// </summary>
public sealed class SubscriptionCardService
{
    /// <summary>
    /// How long a link works after it was made.
    /// </summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromDays(30);

    private const string ProtectionPurpose = "CrestApps.OrchardCore.Subscriptions.Card";

    private readonly ISubscriptionManager _subscriptions;
    private readonly ISubscriptionLifecycleService _lifecycle;
    private readonly IEnumerable<ICheckoutRecurringPaymentMethodProvider> _providers;
    private readonly SignedTokenService _tokens;
    private readonly SiteUrlGenerator _urls;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionCardService"/> class.
    /// </summary>
    /// <param name="subscriptions">The subscriptions.</param>
    /// <param name="lifecycle">What changes the state of a subscription.</param>
    /// <param name="providers">The payment providers that can change the card of an agreement.</param>
    /// <param name="tokens">Signs the links.</param>
    /// <param name="urls">Makes links that work outside a request.</param>
    public SubscriptionCardService(
        ISubscriptionManager subscriptions,
        ISubscriptionLifecycleService lifecycle,
        IEnumerable<ICheckoutRecurringPaymentMethodProvider> providers,
        SignedTokenService tokens,
        SiteUrlGenerator urls)
    {
        _subscriptions = subscriptions;
        _lifecycle = lifecycle;
        _providers = providers;
        _tokens = tokens;
        _urls = urls;
    }

    /// <summary>
    /// Whether the card of a subscription can be changed: its provider can do it, and the subscription runs or is over only
    /// because it was not paid.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public bool CanChange(Subscription subscription)
        => FindProvider(subscription) is not null;

    /// <summary>
    /// Whether the next change also pays a renewal that is owed.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <returns><see langword="true"/> when a renewal is owed.</returns>
    public static bool IsPaymentDue(Subscription subscription)
        => subscription is not null &&
            (subscription.Status == SubscriptionStatus.PastDue || SubscriptionTransitionRules.EndedUnpaid(subscription));

    /// <summary>
    /// Makes the signed token of a subscription's page.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <returns>The token.</returns>
    public string CreateToken(Subscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        return _tokens.Protect(ProtectionPurpose, subscription.ItemId, LinkLifetime);
    }

    /// <summary>
    /// Makes the address of a subscription's page, for a message.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <returns>The address.</returns>
    public Task<string> CreateUrlAsync(Subscription subscription)
        => _urls.GetUrlAsync(SubscriptionRouteNames.Card, new { token = CreateToken(subscription) });

    /// <summary>
    /// Finds the subscription a token names.
    /// </summary>
    /// <param name="token">The token of the link.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The subscription, or <see langword="null"/> when the link was altered or is too old.</returns>
    public async Task<Subscription> FindAsync(string token, CancellationToken cancellationToken = default)
        => _tokens.Unprotect(ProtectionPurpose, token) is { Length: > 0 } subscriptionId
            ? await _subscriptions.FindByIdAsync(subscriptionId, cancellationToken)
            : null;

    /// <summary>
    /// Starts changing the card.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <param name="returnUrl">The absolute address the provider's page returns to.</param>
    /// <param name="cancelUrl">The absolute address for a subscriber who changes their mind.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The provider's answer, or <see langword="null"/> when the card can't be changed.</returns>
    public async Task<RecurringPaymentMethodResult> BeginAsync(Subscription subscription, string returnUrl, string cancelUrl, CancellationToken cancellationToken = default)
    {
        if (FindProvider(subscription) is not { } provider)
        {
            return null;
        }

        var context = CreateContext(subscription);
        context.ReturnUrl = returnUrl;
        context.CancelUrl = cancelUrl;

        return await ApplyAsync(subscription, await provider.BeginPaymentMethodChangeAsync(context, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Finishes changing the card after the provider's page.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <param name="values">The values of the return address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The provider's answer, or <see langword="null"/> when the card can't be changed.</returns>
    public async Task<RecurringPaymentMethodResult> CompleteAsync(Subscription subscription, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken = default)
    {
        if (FindProvider(subscription) is not { } provider)
        {
            return null;
        }

        var context = CreateContext(subscription);
        context.ProviderData = values;

        return await ApplyAsync(subscription, await provider.CompletePaymentMethodChangeAsync(context, cancellationToken), cancellationToken);
    }

    // The provider reports the same cycle again with its webhook, and a cycle is recorded once.
    private async Task<RecurringPaymentMethodResult> ApplyAsync(Subscription subscription, RecurringPaymentMethodResult result, CancellationToken cancellationToken)
    {
        if (result.Payment is { } payment)
        {
            await _lifecycle.RecordRenewalAsync(
                subscription.ItemId,
                payment.PeriodStartUtc,
                new SubscriptionRenewalContext
                {
                    AmountPaid = payment.Amount,
                    PeriodEndUtc = payment.PeriodEndUtc,
                    TransactionId = payment.TransactionId,
                    Source = subscription.ProviderKey,
                },
                cancellationToken);
        }

        return result;
    }

    private static RecurringPaymentMethodContext CreateContext(Subscription subscription)
        => new()
        {
            ProviderSubscriptionId = subscription.ProviderSubscriptionId,
            Amount = subscription.TotalAmount,
            Currency = subscription.Currency,

            // The renewal that failed was for the cycle after the one that was paid. Ending the subscription cut that one
            // short at most to the day it ended.
            UnpaidPeriodStartUtc = IsPaymentDue(subscription) ? subscription.NextBillingUtc ?? subscription.CurrentPeriodEndUtc : null,
        };

    private ICheckoutRecurringPaymentMethodProvider FindProvider(Subscription subscription)
        => subscription is null ||
            string.IsNullOrEmpty(subscription.ProviderSubscriptionId) ||
            !(subscription.Status is SubscriptionStatus.Active or SubscriptionStatus.Trialing || IsPaymentDue(subscription))
            ? null
            : _providers.FirstOrDefault(provider => string.Equals(provider.Key, subscription.ProviderKey, StringComparison.OrdinalIgnoreCase));
}
