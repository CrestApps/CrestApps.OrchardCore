using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Finds the page where a subscriber puts an unpaid renewal right without signing in: the card of the subscription when a
/// payment provider bills it, or the payment that is overdue when this site does.
/// </summary>
public sealed class SubscriptionPaymentPages
{
    private readonly SubscriptionCardService _cards;
    private readonly IEnumerable<ITransactionStore> _transactions;
    private readonly IEnumerable<ITransactionPayLinkService> _payLinks;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionPaymentPages"/> class.
    /// </summary>
    /// <param name="cards">Changes the card of a subscription.</param>
    /// <param name="transactions">The transactions; none when the site keeps no ledger.</param>
    /// <param name="payLinks">Makes the pay link of a transaction; none when transactions have no pay page.</param>
    /// <param name="clock">The clock.</param>
    public SubscriptionPaymentPages(
        SubscriptionCardService cards,
        IEnumerable<ITransactionStore> transactions,
        IEnumerable<ITransactionPayLinkService> payLinks,
        IClock clock)
    {
        _cards = cards;
        _transactions = transactions;
        _payLinks = payLinks;
        _clock = clock;
    }

    /// <summary>
    /// Finds the page of a subscription.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The address, or <see langword="null"/> when there is nothing the subscriber can do online.</returns>
    public async Task<string> FindUrlAsync(Subscription subscription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        if (_cards.CanChange(subscription))
        {
            return await _cards.CreateUrlAsync(subscription);
        }

        if (string.IsNullOrEmpty(subscription.CheckoutSessionId) ||
            _payLinks.FirstOrDefault() is not { } payLinks ||
            _transactions.FirstOrDefault() is not { } transactions)
        {
            return null;
        }

        var now = _clock.UtcNow;
        var unpaid = (await transactions.GetByCheckoutSessionAsync(subscription.CheckoutSessionId, cancellationToken))
            .Where(transaction => TransactionStateMachine.CanRecordPayment(transaction) && transaction.DueUtc <= now)
            .MinBy(transaction => transaction.DueUtc);

        return unpaid is null ? null : await payLinks.CreatePayUrlAsync(unpaid, cancellationToken);
    }
}
