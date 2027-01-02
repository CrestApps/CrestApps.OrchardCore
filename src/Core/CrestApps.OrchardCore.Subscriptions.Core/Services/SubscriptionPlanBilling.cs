using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Has whoever bills an agreement bill another plan: the payment provider, or the ledger of this site for an agreement that
/// is invoiced here.
/// </summary>
public sealed class SubscriptionPlanBilling
{
    /// <summary>
    /// The name under which a payment provider keeps the change it made last.
    /// </summary>
    public const string ChangeMetadataKey = "plan_change_id";

    private readonly IEnumerable<ICheckoutRecurringPaymentProvider> _providers;
    private readonly IEnumerable<ICheckoutRecurringChangePreviewProvider> _previews;
    private readonly ICheckoutPaymentProviderResolver _resolver;
    private readonly SubscriptionPlanLedger _ledger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionPlanBilling"/> class.
    /// </summary>
    /// <param name="providers">The providers that bill agreements.</param>
    /// <param name="previews">The ones that can say what a change costs.</param>
    /// <param name="resolver">Tells an agreement billed here from one a provider bills.</param>
    /// <param name="ledger">The ledger, when the site keeps one.</param>
    public SubscriptionPlanBilling(
        IEnumerable<ICheckoutRecurringPaymentProvider> providers,
        IEnumerable<ICheckoutRecurringChangePreviewProvider> previews,
        ICheckoutPaymentProviderResolver resolver,
        SubscriptionPlanLedger ledger = null)
    {
        _providers = providers;
        _previews = previews;
        _resolver = resolver;
        _ledger = ledger;
    }

    /// <summary>
    /// Says whether this site invoices an agreement itself.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <returns>Whether no payment provider has to be asked.</returns>
    public bool IsInvoicedHere(Subscription subscription)
        => OfflineSubscriptionBilling.IsOffline(subscription, _resolver);

    /// <summary>
    /// Says whether what an agreement bills can be changed.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <returns>Whether it can.</returns>
    public bool CanChange(Subscription subscription)
        => IsInvoicedHere(subscription) ? _ledger is not null : FindProvider(subscription) is not null;

    /// <summary>
    /// Asks what a change charges today. Without a payment provider that can tell, the quote keeps what was worked out here.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The amounts of the provider, or <see langword="null"/> when it isn't one that tells.</returns>
    public async Task<RecurringChangePreview> PreviewAsync(Subscription subscription, SubscriptionPlanChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(change);

        if (IsInvoicedHere(subscription) ||
            _previews.FirstOrDefault(provider => string.Equals(provider.Key, subscription.ProviderKey, StringComparison.OrdinalIgnoreCase)) is not { } preview)
        {
            return null;
        }

        return await preview.PreviewUpdateAsync(CreateContext(subscription, change, inTrial: false), cancellationToken);
    }

    /// <summary>
    /// Has the plan of a change billed from now on, or from the end of the paid period.
    /// </summary>
    /// <param name="subscription">The agreement, still on its old plan.</param>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What the provider answered.</returns>
    public async Task<RecurringUpdateResult> ApplyAsync(Subscription subscription, SubscriptionPlanChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(change);

        var inTrial = SubscriptionTransitionRules.IsInTrial(subscription, change.ProrationUtc);

        if (IsInvoicedHere(subscription))
        {
            await _ledger.ApplyAsync(subscription, change, inTrial, cancellationToken);

            return RecurringUpdateResult.Success();
        }

        return await FindProvider(subscription).UpdateRecurringAsync(CreateContext(subscription, change, inTrial), cancellationToken);
    }

    /// <summary>
    /// Has the plan of an agreement billed as before, after a change that waited was taken back.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="change">The change that is taken back.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What the provider answered.</returns>
    public async Task<RecurringUpdateResult> WithdrawAsync(Subscription subscription, SubscriptionPlanChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(change);

        if (IsInvoicedHere(subscription))
        {
            await _ledger.WithdrawAsync(subscription, cancellationToken);

            return RecurringUpdateResult.Success();
        }

        return await FindProvider(subscription).UpdateRecurringAsync(
            new UpdateRecurringPaymentContext
            {
                ProviderSubscriptionId = subscription.ProviderSubscriptionId,
                Amount = subscription.TotalAmount,
                Currency = subscription.Currency,
                Interval = new BillingDurationKey(subscription.DurationType, Math.Max(1, subscription.BillingDuration)),
                Description = subscription.Title,
                Proration = RecurringProrationBehavior.None,
                FirstBillingUtc = ChangesInterval(subscription, change) ? change.EffectiveUtc : null,
                IdempotencyKey = GetMark(change, isWithdrawn: true),
                Metadata = new Dictionary<string, string> { [ChangeMetadataKey] = GetMark(change, isWithdrawn: true) },
            },
            cancellationToken);
    }

    /// <summary>
    /// Gets what the payment provider keeps with the agreement once a change is made, or taken back.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="isWithdrawn">Whether it is taken back.</param>
    /// <returns>The mark.</returns>
    public static string GetMark(SubscriptionPlanChange change, bool isWithdrawn)
    {
        ArgumentNullException.ThrowIfNull(change);

        return isWithdrawn ? change.Id + "-withdrawn" : change.Id;
    }

    private static UpdateRecurringPaymentContext CreateContext(Subscription subscription, SubscriptionPlanChange change, bool inTrial)
    {
        // A trial bills nothing, and a change that waits must not either.
        var isFree = inTrial || change.AtPeriodEnd;

        return new UpdateRecurringPaymentContext
        {
            ProviderSubscriptionId = subscription.ProviderSubscriptionId,
            Amount = change.Amount,
            Currency = subscription.Currency,
            Interval = new BillingDurationKey(change.DurationType, Math.Max(1, change.BillingDuration)),
            Description = change.Title,
            Proration = isFree ? RecurringProrationBehavior.None : RecurringProrationBehavior.AlwaysInvoice,
            ProrationUtc = isFree ? null : change.ProrationUtc,
            FirstBillingUtc = isFree && ChangesInterval(subscription, change)
                ? inTrial ? subscription.TrialEndsUtc : change.EffectiveUtc
                : null,
            RequiresPayment = !isFree,
            IdempotencyKey = GetMark(change, isWithdrawn: false),
            Metadata = new Dictionary<string, string> { [ChangeMetadataKey] = GetMark(change, isWithdrawn: false) },
        };
    }

    private static bool ChangesInterval(Subscription subscription, SubscriptionPlanChange change)
        => change.DurationType != subscription.DurationType || Math.Max(1, change.BillingDuration) != Math.Max(1, subscription.BillingDuration);

    private ICheckoutRecurringPaymentProvider FindProvider(Subscription subscription)
        => _providers.FirstOrDefault(provider => string.Equals(provider.Key, subscription.ProviderKey, StringComparison.OrdinalIgnoreCase));
}
