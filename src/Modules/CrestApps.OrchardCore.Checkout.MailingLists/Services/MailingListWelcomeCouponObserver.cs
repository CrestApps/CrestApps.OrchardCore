using CrestApps.Core.Security;
using System.Globalization;
using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Checkout.MailingLists.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Checkout.MailingLists.Services;

/// <summary>
/// Issues a list's welcome coupon, once per list and address, ever: at sign-up, or once the address is verified, as the
/// list says. The code is issued under an idempotency key made from the list and a keyed hash of the address's abuse key
/// (never the member id), so unsubscribing and signing up again, or an alias of the same mailbox, returns the code issued
/// before and no second code. A coupon is never given to members added by an admin or an import, or to members the
/// provider reported who never signed up on the site. On a list without confirmation whose coupon waits for
/// verification, it asks the member service to send a claim link instead. The code reaches the person through the
/// neutral seams of mailing lists: the member's profile fields (<see cref="MailingListMember.Fields"/>), which a provider
/// can map to its own fields, and the values and block of <see cref="MailingListMemberContext.Additions"/> for the page and
/// the e-mails, unless the list's provider sends the code itself.
/// </summary>
internal sealed class MailingListWelcomeCouponObserver : MailingListMemberObserverBase
{
    private readonly ICouponIssuer _issuer;
    private readonly ICouponStore _coupons;
    private readonly IKeyedHasher _hasher;
    private readonly IMailingListProviderResolver _providers;
    private readonly ISiteService _siteService;
    private readonly ILocalClock _localClock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public MailingListWelcomeCouponObserver(
        ICouponIssuer issuer,
        ICouponStore coupons,
        IKeyedHasher hasher,
        IMailingListProviderResolver providers,
        ISiteService siteService,
        ILocalClock localClock,
        ILogger<MailingListWelcomeCouponObserver> logger,
        IStringLocalizer<MailingListWelcomeCouponObserver> stringLocalizer)
    {
        _issuer = issuer;
        _coupons = coupons;
        _hasher = hasher;
        _providers = providers;
        _siteService = siteService;
        _localClock = localClock;
        _logger = logger;
        S = stringLocalizer;
    }

    public override async Task SignedUpAsync(MailingListMemberContext context)
    {
        if (Settings(context) is not { } settings)
        {
            return;
        }

        if (settings.Timing == MailingListCouponTiming.AtSignup && context.List.Confirmation != MailingListConfirmation.Provider)
        {
            await IssueAsync(context, settings, showIssuedBefore: false);

            return;
        }

        // A list without confirmation subscribes at once; the coupon waits for the address to be proven by a claim link.
        if (context.List.Confirmation == MailingListConfirmation.None
            && context.Member.Status == MailingListMemberStatus.Subscribed
            && context.Member.EmailVerifiedUtc is null)
        {
            context.RequestsVerification = true;
        }
    }

    public override async Task VerifiedAsync(MailingListMemberContext context)
    {
        if (Settings(context) is not { } settings)
        {
            return;
        }

        // A code issued at sign-up is shown once the address is proven; one waiting for verification is issued now.
        await IssueAsync(context, settings, showIssuedBefore: true);
    }

    private static MailingListWelcomeCoupon Settings(MailingListMemberContext context)
    {
        if (context.Silent || context.List is null || context.Member is null)
        {
            return null;
        }

        return context.List.TryGet<MailingListWelcomeCoupon>(out var settings) && settings is { IsEnabled: true } && (!string.IsNullOrEmpty(settings.CouponId) || !string.IsNullOrEmpty(settings.CouponCode))
            ? settings
            : null;
    }

    private async Task IssueAsync(MailingListMemberContext context, MailingListWelcomeCoupon settings, bool showIssuedBefore)
    {
        var member = context.Member;
        var key = WelcomeCouponKeys.Build(_hasher, context.List.ItemId, member.NormalizedEmail);

        if (key is null)
        {
            return;
        }

        // A list deployed from another site keeps the coupon's code, as the coupon has another id here.
        if (await WelcomeCoupons.FindAsync(_coupons, settings) is not { } coupon)
        {
            _logger.LogWarning("The welcome coupon of mailing list {ListId} was not found.", context.List.ItemId.SanitizeLogValue());

            return;
        }

        // The issuer commits the unit of work inside its lock; the member was saved before the observers ran.
        var result = await _issuer.IssueAsync(new CouponIssueRequest
        {
            CouponId = coupon.ItemId,
            Prefix = settings.Prefix,
            CustomerEmail = string.IsNullOrWhiteSpace(member.Contact?.Email) ? member.NormalizedEmail : member.Contact.Email.Trim(),
            ValidFor = settings.ValidForDays is > 0 ? TimeSpan.FromDays(settings.ValidForDays.Value) : null,
            IdempotencyKey = key,
            Source = new RecordRef(MailingListsConstants.MemberRecordKind, member.ItemId),
        });

        if (!result.Succeeded || result.Code is null)
        {
            _logger.LogWarning("The welcome coupon of mailing list {ListId} could not be issued: {Error}", context.List.ItemId.SanitizeLogValue(), result.Error.SanitizeLogValue());

            return;
        }

        var codeId = string.IsNullOrEmpty(result.Code.ItemId) ? result.Code.Code : result.Code.ItemId;
        var mine = member.TryGet<MailingListMemberWelcomeCoupon>(out var issued)
            && string.Equals(issued?.CodeId, codeId, StringComparison.Ordinal);

        // A repeated key is a code issued before: to this member it is shown again once verified; to anyone else (an
        // alias, or the address signing up again) it is never sent a second time.
        if (result.AlreadyIssued && !(showIssuedBefore && mine))
        {
            return;
        }

        member.Put(new MailingListMemberWelcomeCoupon
        {
            CodeId = codeId,
        });

        var expires = result.Code.ExpiresUtc is { } expiresUtc
            ? (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(expiresUtc, DateTimeKind.Utc))).ToString("g", CultureInfo.CurrentCulture)
            : null;

        member.Fields ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        member.Fields[CheckoutMailingListsConstants.ProfileFields.WelcomeCode] = result.Code.Code;

        if (expires is null)
        {
            member.Fields.Remove(CheckoutMailingListsConstants.ProfileFields.WelcomeCodeExpires);
        }
        else
        {
            member.Fields[CheckoutMailingListsConstants.ProfileFields.WelcomeCodeExpires] = expires;
        }

        // A provider that keeps the code as a profile field of this list (for Mailchimp, the code mapped to a merge field)
        // gets it with the member's next push, which the member service queues when asked to. When the list asks the
        // provider to send the code (its own welcome automation), the site doesn't send it too; when the provider doesn't
        // keep it, the site sends it, so the code is never lost.
        if (_providers.Resolve(context.List) is { } provider && provider.MapsProfileField(context.List, CheckoutMailingListsConstants.ProfileFields.WelcomeCode))
        {
            context.RequestsProviderPush = true;

            if (settings.Delivery == MailingListCouponDelivery.Provider)
            {
                return;
            }
        }

        var url = await DiscountUrlAsync(result.Code.Code);

        context.Additions.Values[CheckoutMailingListsConstants.ProfileFields.WelcomeCode] = result.Code.Code;
        context.Additions.Values[CheckoutMailingListsConstants.WelcomeCodeUrlValue] = url;
        context.Additions.Values[CheckoutMailingListsConstants.ProfileFields.WelcomeCodeExpires] = expires;
        context.Additions.Blocks.Add(new MailingListContentBlock
        {
            Title = S["Your welcome offer"],
            Highlight = result.Code.Code,
            Text = Describe(result.Coupon),
            UntilUtc = result.Code.ExpiresUtc,
            LinkText = S["Use My Offer"],
            LinkUrl = url,
        });
    }

    private string Describe(Coupon coupon)
    {
        if (coupon is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(coupon.Description))
        {
            return coupon.Description;
        }

        return coupon.Kind switch
        {
            CouponKind.Percentage => S["{0}% off", coupon.Percentage.ToString("0.##", CultureInfo.CurrentCulture)],
            CouponKind.FixedAmount => S["{0} {1} off", coupon.Amount.ToString("0.##", CultureInfo.CurrentCulture), coupon.Currency],
            CouponKind.FreeShipping => S["Free shipping"],
            _ => null,
        };
    }

    // The discount link (discount/{code}) keeps the code for the buyer's next checkout. It is sent by e-mail, so it is
    // built on the site's base URL only, never on the request's host, which is whatever the client sent. Without a base
    // URL the code is given without a link.
    private async Task<string> DiscountUrlAsync(string code)
    {
        var site = await _siteService.GetSiteSettingsAsync();

        return string.IsNullOrWhiteSpace(site.BaseUrl)
            ? null
            : site.BaseUrl.TrimEnd('/') + "/discount/" + Uri.EscapeDataString(code);
    }
}
