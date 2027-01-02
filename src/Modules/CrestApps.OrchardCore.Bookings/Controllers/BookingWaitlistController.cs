using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Bookings.ViewModels;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.RateLimits;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Bookings.Controllers;

/// <summary>
/// The storefront's waitlist of full departure dates: joining it from the product's page, and the link of an offer, which
/// opens the product's page with the places kept for the person.
/// </summary>
public sealed class BookingWaitlistController : Controller
{
    private readonly BookingWaitlistService _waitlist;
    private readonly IContentManager _contentManager;
    private readonly INotifier _notifier;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    public BookingWaitlistController(
        BookingWaitlistService waitlist,
        IContentManager contentManager,
        INotifier notifier,
        IStringLocalizer<BookingWaitlistController> stringLocalizer,
        IHtmlLocalizer<BookingWaitlistController> htmlLocalizer)
    {
        _waitlist = waitlist;
        _contentManager = contentManager;
        _notifier = notifier;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    [HttpPost("bookings/waitlist", Name = "BookingWaitlistJoin")]
    [RateLimitGroup(BookingsConstants.WaitlistRateLimitGroup)]
    public async Task<IActionResult> Join(
        string contentItemId,
        string date,
        int people,
        string name,
        string email,
        string attendee,
        string returnUrl,
        [FromServices] UserManager<IUser> userManager,
        [FromServices] BookingAttendeeChoices attendeeChoices,
        [FromServices] IAttemptLimiter limiter)
    {
        // Every entry makes a record and is offered freed places by e-mail, whoever's address it names, so it is held to a limit
        // per client that is always on. A signed-in customer counts by their account. Nothing tells apart the guests of a
        // network every visitor may share, so they count together against a higher limit.
        var client = ClientNetworkKey.ForShopperOrSharedNetwork(HttpContext, signedInByUser: true);

        if (await limiter.AcquireForShopperAndSharedNetworkAsync(BookingsConstants.WaitlistJoinAttemptPolicy, BookingsConstants.WaitlistJoinProxyAttemptPolicy, client, HttpContext.RequestAborted) is { Allowed: false } refused)
        {
            return await RefuseAsync(refused.RetryAfter, returnUrl);
        }

        var item = string.IsNullOrEmpty(contentItemId) ? null : await _contentManager.GetAsync(contentItemId, VersionOptions.Published);
        string userId = null;
        var attendees = new List<PartyRef>();

        // A signed-in shopper waits as themselves, for one of the people they speak for when they choose one.
        if (User.Identity?.IsAuthenticated == true && await userManager.GetUserAsync(User) is { } user)
        {
            userId = await userManager.GetUserIdAsync(user);
            name = user.UserName;
            email = await userManager.GetEmailAsync(user);

            if (PartyRef.TryParse(attendee, out var party) && await attendeeChoices.CanChooseAsync(userId, party, HttpContext.RequestAborted))
            {
                attendees.Add(party);
            }
        }

        var (result, _) = item is null
            ? (BookingWaitlistJoinResult.NoWaitlist, null)
            : await _waitlist.JoinAsync(item, date, people, name, email, userId, attendees, HttpContext.RequestAborted);

        var message = result switch
        {
            BookingWaitlistJoinResult.Joined => S["You're on the waitlist. We'll e-mail you if places free up."],
            BookingWaitlistJoinResult.AlreadyWaiting => S["You're on this date's waitlist already."],
            BookingWaitlistJoinResult.NotFull => S["That date has room. Book it instead."],
            BookingWaitlistJoinResult.NoSuchDate => S["That date can't be waited for. Choose another."],
            BookingWaitlistJoinResult.NoEmail => S["Enter your e-mail address, so we can tell you when places free up."],
            _ => S["This can't be waited for."],
        };
        var succeeded = result == BookingWaitlistJoinResult.Joined;

        if (IsSentByScript())
        {
            return Json(new { succeeded, message = message.Value });
        }

        if (succeeded)
        {
            await _notifier.SuccessAsync(H["{0}", message.Value]);
        }
        else
        {
            await _notifier.WarningAsync(H["{0}", message.Value]);
        }

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : Redirect("~/");
    }

    /// <summary>
    /// Leads to the site's home page. A refused post shows a page at this address, and the market picker of the site's header
    /// returns the shopper to the address they are on.
    /// </summary>
    [HttpGet("bookings/waitlist")]
    public IActionResult ReturnToSite()
        => Redirect("~/");

    [HttpGet("bookings/waitlist/offer", Name = "BookingWaitlistOffer")]
    public async Task<IActionResult> Offer(string token, [FromServices] SignedTokenService tokens, [FromServices] IBookingWaitlistStore entries)
    {
        var entryId = string.IsNullOrWhiteSpace(token) ? null : tokens.Unprotect(BookingsConstants.WaitlistOfferPurpose, token);
        var entry = string.IsNullOrEmpty(entryId) ? null : await entries.FindByIdAsync(entryId, HttpContext.RequestAborted);
        var item = entry is null ? null : await _contentManager.GetAsync(entry.ContentItemId, VersionOptions.Published);

        if (item is null)
        {
            await _notifier.WarningAsync(H["This offer has ended."]);

            return Redirect("~/");
        }

        var metadata = await _contentManager.PopulateAspectAsync<ContentItemMetadata>(item);
        var values = new RouteValueDictionary(metadata.DisplayRouteValues) { ["date"] = entry.SlotKey };

        // An offer that ended still opens the product, which says the date is full.
        if (entry.Status == BookingWaitlistStatus.Offered)
        {
            values["offer"] = token;
        }
        else
        {
            await _notifier.WarningAsync(entry.Status == BookingWaitlistStatus.Booked
                ? H["You booked the places offered to you already."]
                : H["The places offered to you aren't kept for you any more."]);
        }

        return Redirect(Url.RouteUrl(values));
    }

    // The product's page sends the form with a script, which shows the message under it. Without scripts the form posts, and
    // the answer is a page of its own that leads back: the product isn't read for a refused post.
    private async Task<IActionResult> RefuseAsync(TimeSpan retryAfter, string returnUrl)
    {
        var message = S.Plural(
            ThrottlingServiceCollectionExtensions.GetMinutesToWait(retryAfter),
            "You weren't added to the waitlist: too many requests were made in a short time. Try again in 1 minute.",
            "You weren't added to the waitlist: too many requests were made in a short time. Try again in {0} minutes.");

        if (IsSentByScript())
        {
            await ThrottlingServiceCollectionExtensions.WriteTooManyRequestsAsync(HttpContext, retryAfter, message, HttpContext.RequestAborted);

            return new EmptyResult();
        }

        ThrottlingServiceCollectionExtensions.SetTooManyRequests(HttpContext, retryAfter);

        return View("Refused", new BookingWaitlistRefusedViewModel
        {
            Message = message,
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/"),
        });
    }

    private bool IsSentByScript()
        => Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase);
}
