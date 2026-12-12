using CrestApps.Core.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Bookings.Models;

/// <summary>
/// Who one person of a booking, or of a waitlist entry, is: a party of any kind, such as a user, a contact or a customer.
/// </summary>
public sealed class BookingAttendee
{
    /// <summary>
    /// Gets or sets which person of the booking it is, from 0, in the order the travelers are asked for.
    /// </summary>
    public int Person { get; set; }

    /// <summary>
    /// Gets or sets the party the person is.
    /// </summary>
    public PartyRef Party { get; set; }
}

/// <summary>
/// Someone waiting for a place on a full departure date. When places free up, the first person waiting whose party fits is
/// offered them: the places are kept for them for the product's offer hours, then pass to the next person.
/// </summary>
public sealed class BookingWaitlistEntry : CatalogItem
{
    /// <summary>
    /// Gets or sets the booking product.
    /// </summary>
    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the product's title when the person joined.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the date waited for, as <c>yyyy-MM-dd</c> in the site's time zone.
    /// </summary>
    public string SlotKey { get; set; }

    /// <summary>
    /// Gets or sets when the date starts.
    /// </summary>
    public DateTime StartsUtc { get; set; }

    /// <summary>
    /// Gets or sets how many places are wanted.
    /// </summary>
    public int People { get; set; }

    /// <summary>
    /// Gets or sets the user waiting, when they were signed in.
    /// </summary>
    public string UserId { get; set; }

    public string CustomerName { get; set; }

    public string CustomerEmail { get; set; }

    /// <summary>
    /// Gets or sets who the places are for, when they're known, such as a child. They become the booking's attendees.
    /// </summary>
    public List<BookingAttendee> Attendees { get; set; } = [];

    public BookingWaitlistStatus Status { get; set; }

    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the places were offered.
    /// </summary>
    public DateTime? OfferedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the offer ends and the places pass to the next person.
    /// </summary>
    public DateTime? OfferExpiresUtc { get; set; }

    /// <summary>
    /// Gets or sets the booking made from the offer.
    /// </summary>
    public string BookingId { get; set; }

    /// <summary>
    /// Gets or sets when the person booked, left the list or their offer ended.
    /// </summary>
    public DateTime? ClosedUtc { get; set; }
}

public enum BookingWaitlistStatus
{
    /// <summary>
    /// Waiting for places to free up.
    /// </summary>
    Waiting = 0,

    /// <summary>
    /// Places are kept for the person until the offer ends.
    /// </summary>
    Offered = 1,

    /// <summary>
    /// The person booked the places offered.
    /// </summary>
    Booked = 2,

    /// <summary>
    /// The offer ended unbooked, or the date passed while the person waited.
    /// </summary>
    Expired = 3,

    /// <summary>
    /// The person left the list, or the store took them off it.
    /// </summary>
    Removed = 4,
}

/// <summary>
/// Why someone couldn't join a date's waitlist.
/// </summary>
public enum BookingWaitlistJoinResult
{
    Joined = 0,

    /// <summary>
    /// The product isn't a departure with a waitlist.
    /// </summary>
    NoWaitlist = 1,

    /// <summary>
    /// The date isn't one of the product's, is closed, or has passed.
    /// </summary>
    NoSuchDate = 2,

    /// <summary>
    /// The date has room: it can be booked instead.
    /// </summary>
    NotFull = 3,

    /// <summary>
    /// The person is waiting for the date already.
    /// </summary>
    AlreadyWaiting = 4,

    /// <summary>
    /// No e-mail address to tell the person about an offer.
    /// </summary>
    NoEmail = 5,
}
