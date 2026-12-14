using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Core.Services;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// E-mails the people on a waitlist: that they joined, and that places freed up for them, with a signed link that opens
/// the product's page with the places kept for them. The link works until the offer ends.
/// </summary>
internal sealed class BookingWaitlistEmailHandler : IBookingWaitlistHandler
{
    // The link outlives the offer a little, so one opened at the last minute still says what happened.
    private static readonly TimeSpan _linkMargin = TimeSpan.FromHours(1);

    private readonly BookingEmailSender _emails;
    private readonly SignedTokenService _tokens;
    private readonly SiteUrlGenerator _urls;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;

    public BookingWaitlistEmailHandler(
        BookingEmailSender emails,
        SignedTokenService tokens,
        SiteUrlGenerator urls,
        ISiteService siteService,
        IClock clock)
    {
        _emails = emails;
        _tokens = tokens;
        _urls = urls;
        _siteService = siteService;
        _clock = clock;
    }

    public Task JoinedAsync(BookingWaitlistEntry entry, CancellationToken cancellationToken = default)
        => _emails.SendWaitlistJoinedAsync(entry, cancellationToken);

    public async Task OfferedAsync(BookingWaitlistEntry entry, CancellationToken cancellationToken = default)
    {
        var lifetime = (entry.OfferExpiresUtc ?? _clock.UtcNow) - _clock.UtcNow + _linkMargin;
        var token = _tokens.Protect(BookingsConstants.WaitlistOfferPurpose, entry.ItemId, lifetime);
        var url = await _urls.GetUrlAsync("BookingWaitlistOffer", new { token });
        var site = await _siteService.GetSiteSettingsAsync();
        var timeZone = !string.IsNullOrEmpty(site?.TimeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(site.TimeZoneId, out var zone)
            ? zone
            : TimeZoneInfo.Utc;

        await _emails.SendWaitlistOfferAsync(entry, url, timeZone, cancellationToken);
    }
}
