using System.Net;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Writes to a subscriber about their subscription, in the language they bought it in, with a link to where they pay
/// without signing in.
/// </summary>
internal sealed class SubscriptionNoticeSender
{
    private readonly SubscriptionPaymentPages _pages;
    private readonly SubscriptionCardService _cards;
    private readonly ICustomerContactResolver _contacts;
    private readonly ICommerceEmailSender _email;
    private readonly SiteUrlGenerator _urls;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    public SubscriptionNoticeSender(
        SubscriptionPaymentPages pages,
        SubscriptionCardService cards,
        ICustomerContactResolver contacts,
        ICommerceEmailSender email,
        SiteUrlGenerator urls,
        ILocalClock localClock,
        IStringLocalizer<SubscriptionNoticeSender> stringLocalizer)
    {
        _pages = pages;
        _cards = cards;
        _contacts = contacts;
        _email = email;
        _urls = urls;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Sends one e-mail.
    /// </summary>
    /// <param name="subscription">The subscription it is about.</param>
    /// <param name="emailKind">The kind of e-mail, whose template the store can write.</param>
    /// <param name="build">Writes its text. It is called in the culture of the e-mail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<SubscriptionNoticeResult> SendAsync(
        Subscription subscription,
        string emailKind,
        Func<SubscriptionNotice, SubscriptionNoticeText> build,
        CancellationToken cancellationToken)
    {
        var guest = subscription.OwnerKind == CustomerOwnerKind.Guest;
        var owner = guest ? CustomerOwner.ForGuest(subscription.OwnerId) : CustomerOwner.ForUser(subscription.OwnerId);
        var contact = await _contacts.ResolveAsync(
            owner,
            guest ? new CustomerContact { DisplayName = subscription.GuestContactName, Email = subscription.GuestContactEmail } : null,
            cancellationToken);

        if (string.IsNullOrEmpty(contact?.Email))
        {
            return SubscriptionNoticeResult.NoAddress;
        }

        if (!_email.CanSend)
        {
            return SubscriptionNoticeResult.MailIsOff;
        }

        var payUrl = await _pages.FindUrlAsync(subscription, cancellationToken);
        var notice = new SubscriptionNotice
        {
            Subscription = subscription,
            SubscriberName = contact.DisplayName,
            PayUrl = payUrl,
            AccountUrl = guest ? null : await _urls.GetUrlAsync(SubscriptionRouteNames.AccountSubscriptions, null),
            ChangesCard = payUrl is not null && _cards.CanChange(subscription),
            GraceEnds = await ToLocalAsync(subscription.GraceEndsUtc),
            TrialEnds = await ToLocalAsync(subscription.TrialEndsUtc),
        };

        var sent = await _email.SendAsync(
            new CommerceEmail
            {
                Kind = emailKind,
                To = contact.Email,
                Culture = subscription.Culture,
                Reference = subscription.ItemId,
                Models = new Dictionary<string, object>(StringComparer.Ordinal) { ["Subscription"] = subscription },
            },
            _ => Task.FromResult(Compose(notice, build(notice))),
            cancellationToken);

        return sent ? SubscriptionNoticeResult.Sent : SubscriptionNoticeResult.Failed;
    }

    private CommerceEmailContent Compose(SubscriptionNotice notice, SubscriptionNoticeText written)
    {
        string greeting = string.IsNullOrEmpty(notice.SubscriberName) ? S["Hello,"] : S["Hello {0},", notice.SubscriberName];
        string[] text = [greeting, .. written.Lines];
        var values = new Dictionary<string, string>(written.Values ?? new Dictionary<string, string>())
        {
            ["SubscriberName"] = notice.SubscriberName,
            ["Amount"] = CurrencyFormat.WithCode(notice.Subscription.TotalAmount, notice.Subscription.Currency),
            ["PayUrl"] = notice.PayUrl,
            ["AccountUrl"] = notice.AccountUrl,
        };

        return new CommerceEmailContent
        {
            Subject = written.Subject,
            Text = string.Join("\n\n", written.Url is null ? text : [.. text, written.Url]),
            Html = string.Concat(text.Select(line => $"<p>{WebUtility.HtmlEncode(line)}</p>")) +
                (written.Url is null ? null : $"<p><a href=\"{WebUtility.HtmlEncode(written.Url)}\">{WebUtility.HtmlEncode(written.LinkText)}</a></p>"),
            Values = values,
        };
    }

    private async Task<DateTime?> ToLocalAsync(DateTime? utc)
        => utc is { } value ? (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(value, DateTimeKind.Utc))).DateTime : null;
}
