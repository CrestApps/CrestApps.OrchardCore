using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Tells a subscriber by e-mail that the site they bought was suspended because its subscription is not current, and how it
/// comes back. It is sent after the change is saved, and not when the site runs again by then.
/// </summary>
internal sealed class SoldSiteSuspendedNotice
{
    private readonly ISubscriptionManager _subscriptions;
    private readonly ITenantProvisioningJobStore _jobs;
    private readonly SoldSiteStates _states;
    private readonly SubscriptionNoticeSender _sender;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public SoldSiteSuspendedNotice(
        ISubscriptionManager subscriptions,
        ITenantProvisioningJobStore jobs,
        SoldSiteStates states,
        SubscriptionNoticeSender sender,
        ILogger<SoldSiteSuspendedNotice> logger,
        IStringLocalizer<SoldSiteSuspendedNotice> stringLocalizer)
    {
        _subscriptions = subscriptions;
        _jobs = jobs;
        _states = states;
        _sender = sender;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Sends the e-mail.
    /// </summary>
    /// <param name="subscriptionId">The subscription the site was bought with.</param>
    /// <param name="jobId">The job that created the site.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task SendAsync(string subscriptionId, string jobId, CancellationToken cancellationToken = default)
    {
        if (await _subscriptions.FindByIdAsync(subscriptionId, cancellationToken) is not { } subscription ||
            await _jobs.FindByIdAsync(jobId, cancellationToken) is not { } job ||
            await _states.IsRunningAsync(job, cancellationToken))
        {
            return;
        }

        var result = await _sender.SendAsync(subscription, SubscriptionEmailKinds.SiteSuspended, notice => BuildText(notice, job), cancellationToken);

        if (result != SubscriptionNoticeResult.Sent && _logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning("The subscriber of '{SubscriptionId}' was not told that their site was suspended: {Result}.", subscriptionId, result);
        }
    }

    private SubscriptionNoticeText BuildText(SubscriptionNotice notice, TenantProvisioningJob job)
    {
        var subscription = notice.Subscription;
        var site = job.SiteTitle;
        var amount = CurrencyFormat.WithCode(subscription.TotalAmount, subscription.Currency);
        var isUnpaid = SubscriptionCardService.IsPaymentDue(subscription);

        string[] lines =
        [
            isUnpaid
                ? S["We have not received your payment of {0} for {1}, so your site {2} is suspended.", amount, subscription.Title, site]
                : S["Your subscription {0} is no longer active, so your site {1} is suspended.", subscription.Title, site],
            S["Nobody can open it, but nothing on it is deleted."],
            isUnpaid && notice.PayUrl is not null ? S["It starts again as soon as you pay. You don't need to sign in."] : S["Contact us to start it again."],
        ];

        return new SubscriptionNoticeText(
            S["Your site {0} is suspended", site],
            lines,
            isUnpaid && notice.PayUrl is not null ? notice.PayUrl : notice.AccountUrl,
            isUnpaid && notice.PayUrl is not null ? S["Pay {0}", amount] : S["See your subscriptions"],
            new Dictionary<string, string> { ["SiteName"] = site, ["SiteUrl"] = job.SiteUrl });
    }
}
