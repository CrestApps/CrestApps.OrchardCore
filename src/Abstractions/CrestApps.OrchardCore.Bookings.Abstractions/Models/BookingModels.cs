using System.Text.Json.Nodes;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Bookings.Models;

/// <summary>
/// One date of a booking product and how much of it is taken: a departure, a night or a time slot. A departure's dates
/// are added by the store; a night or a time slot is made the first time it's held, or when the store changes it.
/// </summary>
public sealed class BookingSlot : CatalogItem
{
    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the date, as <c>yyyy-MM-dd</c>, or the time, as <c>yyyy-MM-ddTHH:mm</c>, in the site's time zone.
    /// </summary>
    public string SlotKey { get; set; }

    public DateTime StartsUtc { get; set; }

    public int Capacity { get; set; }

    /// <summary>
    /// Gets or sets how much unpaid orders hold.
    /// </summary>
    public int Held { get; set; }

    /// <summary>
    /// Gets or sets how much paid bookings take.
    /// </summary>
    public int Sold { get; set; }

    /// <summary>
    /// Gets or sets how much is kept for people on the date's waitlist who were offered a place and haven't booked it yet.
    /// </summary>
    public int Offered { get; set; }

    /// <summary>
    /// Gets or sets the date's own price, in the product's currency, in place of the product's, such as a departure
    /// in high season, or <see langword="null"/>.
    /// </summary>
    public decimal? Price { get; set; }

    /// <summary>
    /// Gets or sets whether the date can't be booked any more.
    /// </summary>
    public bool Closed { get; set; }

    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets how much anyone can still book: the capacity less what is held, sold and offered to the waitlist.
    /// </summary>
    public int Remaining
        => Math.Max(0, Capacity - Held - Sold - Offered);
}

/// <summary>
/// A booked order line: what was booked, for when, how much of the dates it takes, and where it is.
/// </summary>
public sealed class Booking : CatalogItem
{
    public string OrderId { get; set; }

    public string OrderNumber { get; set; }

    public string LineId { get; set; }

    /// <summary>
    /// Gets or sets the cart the order was placed from, so that cart's own unpaid order doesn't count against it.
    /// </summary>
    public string CartId { get; set; }

    public string ContentItemId { get; set; }

    public string Title { get; set; }

    public BookingKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the dates it takes: the departure, every night of the stay, or the time slot.
    /// </summary>
    public List<string> SlotKeys { get; set; } = [];

    /// <summary>
    /// Gets or sets the resource calendar the booking reserves, such as a field's, taken from the product when it was booked.
    /// </summary>
    public string ResourceCalendarId { get; set; }

    public DateTime StartsUtc { get; set; }

    public DateTime? EndsUtc { get; set; }

    /// <summary>
    /// Gets or sets the series the booking is one time of, when it was booked to repeat, such as every Tuesday at 18:00 for a
    /// season: every time of the series is its own booking with the same series, order and order line. <see langword="null"/>
    /// for a booking that doesn't repeat.
    /// </summary>
    public string SeriesId { get; set; }

    /// <summary>
    /// Gets or sets how the series repeats, as an RFC 5545 recurrence rule without the <c>RRULE:</c> prefix, such as
    /// <c>FREQ=WEEKLY;INTERVAL=2;COUNT=10</c>.
    /// </summary>
    public string SeriesRule { get; set; }

    /// <summary>
    /// Gets or sets which time of its series the booking is, from 1.
    /// </summary>
    public int SeriesIndex { get; set; }

    /// <summary>
    /// Gets or sets how many times the series was booked for.
    /// </summary>
    public int SeriesCount { get; set; }

    /// <summary>
    /// Gets or sets how many units were booked, such as rooms.
    /// </summary>
    public int Units { get; set; }

    /// <summary>
    /// Gets or sets how many people in all.
    /// </summary>
    public int People { get; set; }

    /// <summary>
    /// Gets or sets how much of each date it takes: seats for a departure, units otherwise.
    /// </summary>
    public int Seats { get; set; }

    public string OccupancyLabel { get; set; }

    public BookingStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when an unpaid booking's hold on its dates ends, or <see langword="null"/> for a request the store
    /// hasn't answered, which holds them until it's declined or expires.
    /// </summary>
    public DateTime? HoldExpiresUtc { get; set; }

    public string UserId { get; set; }

    public string CustomerName { get; set; }

    public string CustomerEmail { get; set; }

    public decimal Total { get; set; }

    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets each traveler's details, as the Traveler content type's parts and fields.
    /// </summary>
    public List<JsonObject> Travelers { get; set; } = [];

    /// <summary>
    /// Gets or sets who each person of the booking is, when they're known: a user, a contact, a customer or another party,
    /// such as the child who attends a camp. A person who isn't linked to anyone has no entry.
    /// </summary>
    public List<BookingAttendee> Attendees { get; set; } = [];

    /// <summary>
    /// Gets or sets the waitlist entry whose offer the booking took, or <see langword="null"/>.
    /// </summary>
    public string WaitlistEntryId { get; set; }

    /// <summary>
    /// Gets or sets the cancellation policy as it was when it was booked.
    /// </summary>
    public List<BookingCancellationTier> CancellationTiers { get; set; } = [];

    public decimal? CancellationFee { get; set; }

    public decimal? Refunded { get; set; }

    public string CancelReason { get; set; }

    public DateTime CreatedUtc { get; set; }

    public DateTime ModifiedUtc { get; set; }

    public DateTime? ConfirmedUtc { get; set; }

    public DateTime? CompletedUtc { get; set; }

    public DateTime? CanceledUtc { get; set; }
}

public enum BookingStatus
{
    /// <summary>
    /// The order isn't paid yet; its dates are held for it.
    /// </summary>
    Held = 0,

    /// <summary>
    /// The buyer asked, and the store hasn't confirmed it yet; its dates are held for it.
    /// </summary>
    Requested = 1,

    /// <summary>
    /// Paid, or a deposit paid, and booked.
    /// </summary>
    Confirmed = 2,

    Completed = 3,

    /// <summary>
    /// The buyer didn't come.
    /// </summary>
    NoShow = 4,

    Canceled = 5,

    /// <summary>
    /// The order wasn't paid in time, and its dates were given back.
    /// </summary>
    Expired = 6,
}

/// <summary>
/// What's left to pay on an order whose bookings were paid by deposit: owed on the ledger, due some days before the
/// earliest of them, and charged then to the card the deposit was paid with.
/// </summary>
public sealed class BookingBalance : CatalogItem
{
    public string OrderId { get; set; }

    public string OrderNumber { get; set; }

    /// <summary>
    /// Gets or sets the ledger transaction the balance is owed on.
    /// </summary>
    public string TransactionId { get; set; }

    /// <summary>
    /// Gets or sets the checkout that paid the deposit and kept the card.
    /// </summary>
    public string DepositSessionId { get; set; }

    public string OwnerId { get; set; }

    public string CustomerName { get; set; }

    public string CustomerEmail { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; }

    public DateTime DueUtc { get; set; }

    public BookingBalanceStatus Status { get; set; }

    public int Attempts { get; set; }

    public DateTime? LastAttemptUtc { get; set; }

    public DateTime? NextAttemptUtc { get; set; }

    public string LastFailure { get; set; }

    public DateTime CreatedUtc { get; set; }
}

public enum BookingBalanceStatus
{
    /// <summary>
    /// Charged to the kept card when it's due.
    /// </summary>
    Scheduled = 0,

    Paid = 1,

    /// <summary>
    /// The card was declined every time; the buyer pays it from the reminder's pay link.
    /// </summary>
    Failed = 2,

    /// <summary>
    /// Not owed any more, such as after a cancellation.
    /// </summary>
    Canceled = 3,
}

/// <summary>
/// What a payment toward bookings paid for.
/// </summary>
public enum BookingPaymentKind
{
    /// <summary>
    /// The whole price, when the order was paid.
    /// </summary>
    FullPayment = 0,

    /// <summary>
    /// A deposit, when the order was paid and the rest is owed later.
    /// </summary>
    Deposit = 1,

    /// <summary>
    /// What was left to pay after a deposit.
    /// </summary>
    Balance = 2,
}
