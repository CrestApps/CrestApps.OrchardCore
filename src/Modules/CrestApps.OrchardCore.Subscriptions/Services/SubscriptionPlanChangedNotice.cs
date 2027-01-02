using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Subscriptions.Core;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Tells a subscriber by e-mail which plan their subscription is on now and what it costs from now on.
/// </summary>
internal sealed class SubscriptionPlanChangedNotice
{
    private readonly ISubscriptionManager _subscriptions;
    private readonly SubscriptionNoticeSender _sender;
    private readonly SubscriptionDisplayText _displayText;
    private readonly ILocalClock _localClock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public SubscriptionPlanChangedNotice(
        ISubscriptionManager subscriptions,
        SubscriptionNoticeSender sender,
        SubscriptionDisplayText displayText,
        ILocalClock localClock,
        ILogger<SubscriptionPlanChangedNotice> logger,
        IStringLocalizer<SubscriptionPlanChangedNotice> stringLocalizer)
    {
        _subscriptions = subscriptions;
        _sender = sender;
        _displayText = displayText;
        _localClock = localClock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Sends the e-mail.
    /// </summary>
    /// <param name="subscriptionId">The subscription.</param>
    /// <param name="previousPlan">What the plan before was called.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task SendAsync(string subscriptionId, string previousPlan, CancellationToken cancellationToken = default)
    {
        if (await _subscriptions.FindByIdAsync(subscriptionId, cancellationToken) is not { } subscription)
        {
            return;
        }

        DateTime? nextPayment = subscription.NextBillingUtc is { } next
            ? (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(next, DateTimeKind.Utc))).DateTime
            : null;

        var result = await _sender.SendAsync(subscription, SubscriptionEmailKinds.PlanChanged, notice => BuildText(notice, previousPlan, nextPayment), cancellationToken);

        // A site that sends no e-mail, or a subscriber without an address, is no failure.
        if (result == SubscriptionNoticeResult.Failed && _logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning("The subscriber of '{SubscriptionId}' was not told that their plan was changed.", subscriptionId);
        }
    }

    private SubscriptionNoticeText BuildText(SubscriptionNotice notice, string previousPlan, DateTime? nextPayment)
    {
        var subscription = notice.Subscription;
        var amount = CurrencyFormat.WithCode(subscription.TotalAmount, subscription.Currency);
        var interval = _displayText.BillingInterval(subscription.BillingDuration, subscription.DurationType);
        var lines = new List<string>
        {
            S["Your subscription was changed from {0} to {1}.", previousPlan, subscription.Title],
            S["It costs {0} {1}.", amount, interval],
        };

        if (nextPayment is { } date)
        {
            lines.Add(S["Your next payment is on {0:D}.", date]);
        }

        lines.Add(S["If you didn't ask for this change, contact us."]);

        return new SubscriptionNoticeText(
            S["Your plan is now {0}", subscription.Title],
            [.. lines],
            notice.AccountUrl,
            S["See your subscriptions"],
            new Dictionary<string, string>
            {
                ["PreviousPlan"] = previousPlan,
                ["NextPayment"] = nextPayment?.ToString("D", System.Globalization.CultureInfo.CurrentCulture),
            });
    }
}
