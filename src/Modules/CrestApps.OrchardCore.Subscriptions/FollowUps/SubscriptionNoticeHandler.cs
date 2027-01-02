using System.Globalization;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.FollowUps;

/// <summary>
/// Tells a subscriber by e-mail that a renewal was not paid, that the days they keep access without paying are ending, or that
/// a free trial is ending, with a link to the page where they can put it right without signing in.
/// </summary>
internal sealed class SubscriptionNoticeHandler : IFollowUpKindHandler
{
    private readonly ISubscriptionManager _subscriptions;
    private readonly SubscriptionNoticeSender _sender;
    private readonly SubscriptionDisplayText _displayText;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public SubscriptionNoticeHandler(
        ISubscriptionManager subscriptions,
        SubscriptionNoticeSender sender,
        SubscriptionDisplayText displayText,
        IClock clock,
        IStringLocalizer<SubscriptionNoticeHandler> stringLocalizer)
    {
        _subscriptions = subscriptions;
        _sender = sender;
        _displayText = displayText;
        _clock = clock;
        S = stringLocalizer;
    }

    public async Task<FollowUpStepResult> SendAsync(FollowUpStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var kind = context.FollowUp.Kind;
        var subscription = await _subscriptions.FindByIdAsync(context.FollowUp.Subject.Id, cancellationToken);

        if (FindReasonToStop(kind, subscription) is { } reason)
        {
            return FollowUpStepResult.Stop(reason);
        }

        var result = await _sender.SendAsync(subscription, EmailKindOf(kind), notice => BuildText(kind, notice), cancellationToken);

        return result switch
        {
            SubscriptionNoticeResult.Sent => FollowUpStepResult.Sent(),
            SubscriptionNoticeResult.NoAddress => FollowUpStepResult.Stop(S["The subscriber has no e-mail address."]),
            SubscriptionNoticeResult.MailIsOff => FollowUpStepResult.Skipped(S["E-mail isn't set up."]),
            _ => FollowUpStepResult.Retry(S["The e-mail could not be sent."]),
        };
    }

    private string FindReasonToStop(string kind, Subscription subscription)
    {
        if (kind == SubscriptionFollowUpKinds.TrialEnding)
        {
            return subscription is { Status: SubscriptionStatus.Trialing, CancelAtPeriodEnd: false } && subscription.TrialEndsUtc > _clock.UtcNow
                ? null
                : S["The subscription is no longer in a trial that goes on."].Value;
        }

        if (subscription is not { Status: SubscriptionStatus.PastDue })
        {
            return S["The subscription no longer waits for a payment."];
        }

        return kind == SubscriptionFollowUpKinds.GraceEnding && !(subscription.GraceEndsUtc > _clock.UtcNow)
            ? S["The days to pay are over."].Value
            : null;
    }

    private static string EmailKindOf(string kind)
        => kind switch
        {
            SubscriptionFollowUpKinds.TrialEnding => SubscriptionEmailKinds.TrialEnding,
            SubscriptionFollowUpKinds.GraceEnding => SubscriptionEmailKinds.GraceEnding,
            _ => SubscriptionEmailKinds.PastDue,
        };

    // Called in the culture of the e-mail, so every text and date is written in the subscriber's language.
    private SubscriptionNoticeText BuildText(string kind, SubscriptionNotice notice)
    {
        var subscription = notice.Subscription;
        var title = subscription.Title;
        var amount = CurrencyFormat.WithCode(subscription.TotalAmount, subscription.Currency);
        var graceEnds = Format(notice.GraceEnds);
        var trialEnds = Format(notice.TrialEnds);

        var (subject, lines) = kind switch
        {
            SubscriptionFollowUpKinds.TrialEnding => (S["Your free trial of {0} ends on {1}", title, trialEnds].Value, TrialLines(notice, title, amount, trialEnds)),
            SubscriptionFollowUpKinds.GraceEnding => (S["{0} stops on {1} unless it is paid", title, graceEnds].Value, UnpaidLines(notice, title, amount, graceEnds)),
            _ => (S["Your payment for {0} is overdue", title].Value, UnpaidLines(notice, title, amount, graceEnds)),
        };

        var (url, label) = kind == SubscriptionFollowUpKinds.TrialEnding
            ? (notice.ChangesCard ? notice.PayUrl : notice.AccountUrl, notice.ChangesCard ? S["Change your card"].Value : S["See your subscriptions"].Value)
            : (notice.PayUrl ?? notice.AccountUrl, notice.PayUrl is null ? S["See your subscriptions"].Value : S["Pay {0}", amount].Value);

        return new SubscriptionNoticeText(subject, [.. lines], url, label, new Dictionary<string, string>
        {
            ["GraceEnds"] = graceEnds,
            ["TrialEnds"] = trialEnds,
        });
    }

    private IEnumerable<string> UnpaidLines(SubscriptionNotice notice, string title, string amount, string graceEnds)
    {
        yield return S["We have not received your payment of {0} for {1}.", amount, title];

        if (graceEnds is not null && notice.Subscription.GraceEndsUtc > _clock.UtcNow)
        {
            yield return notice.Subscription.Entitlements.Any(entitlement => entitlement.Kind == SubscriptionConstants.EntitlementKinds.Tenant)
                ? S["Everything keeps working until {0}. If the payment is still missing then, your site stops working until you pay. Nothing on it is deleted.", graceEnds]
                : S["Everything keeps working until {0}. If the payment is still missing then, the subscription ends.", graceEnds];
        }

        yield return (notice.PayUrl, notice.ChangesCard, notice.AccountUrl) switch
        {
            (not null, true, _) => S["You can enter a card and pay online; you don't need to sign in."],
            (not null, _, _) => S["You can pay online; you don't need to sign in."],
            (_, _, not null) => S["Sign in to see your subscription, or contact us to pay."],
            _ => S["Contact us to pay."],
        };
    }

    private IEnumerable<string> TrialLines(SubscriptionNotice notice, string title, string amount, string trialEnds)
    {
        var subscription = notice.Subscription;

        yield return S["Your free trial of {0} ends on {1}.", title, trialEnds];

        if (subscription.TotalAmount > 0m)
        {
            var interval = _displayText.BillingInterval(subscription.BillingDuration, subscription.DurationType);

            yield return string.IsNullOrEmpty(subscription.ProviderSubscriptionId)
                ? S["After that it costs {0} {1}, and we ask you to pay when the trial ends.", amount, interval]
                : S["After that it costs {0} {1}, charged to the card you gave us. You don't have to do anything to keep it.", amount, interval];
        }

        yield return (notice.ChangesCard, notice.AccountUrl) switch
        {
            (true, not null) => S["You can change the card with the link below. To stop before you are charged, sign in and cancel the subscription in your account."],
            (true, _) => S["You can change the card with the link below. To stop before you are charged, contact us."],
            (_, not null) => S["To stop it, sign in and cancel the subscription in your account."],
            _ => S["To stop it, contact us."],
        };
    }

    private static string Format(DateTime? date)
        => date?.ToString("D", CultureInfo.CurrentCulture);
}
