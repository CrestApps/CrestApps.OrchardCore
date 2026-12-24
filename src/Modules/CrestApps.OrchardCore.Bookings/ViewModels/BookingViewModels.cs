using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Bookings.ViewModels;

/// <summary>
/// The Booking part's editor. Amounts are text, read in the invariant culture, so an admin in any language enters
/// 24.50 the same way.
/// </summary>
public class BookingPartViewModel
{
    public BookingKind Kind { get; set; }

    public int Capacity { get; set; }

    public bool PricePerPerson { get; set; }

    public List<BookingOccupancyViewModel> Occupancies { get; set; } = [];

    public int MinNights { get; set; }

    public int MaxNights { get; set; }

    public decimal? WeekendPrice { get; set; }

    public List<BookingHoursViewModel> Hours { get; set; } = [];

    public int SlotMinutes { get; set; }

    public int MaxOccurrences { get; set; }

    public int DaysAhead { get; set; }

    public decimal? DepositPercent { get; set; }

    public int BalanceDueDaysBefore { get; set; }

    public List<BookingCancellationTierViewModel> CancellationTiers { get; set; } = [];

    public bool RequestToBook { get; set; }

    public bool AskForTravelers { get; set; }

    public bool Waitlist { get; set; }

    public int WaitlistOfferHours { get; set; } = 24;

    [BindNever]
    public string ContentItemId { get; set; }

    [BindNever]
    public string Currency { get; set; }
}

public class BookingOccupancyViewModel
{
    public string Id { get; set; }

    public string Label { get; set; }

    public int? People { get; set; }

    public decimal? PriceAdjustment { get; set; }
}

public class BookingHoursViewModel
{
    public DayOfWeek Day { get; set; }

    public bool Open { get; set; }

    public string Opens { get; set; }

    public string Closes { get; set; }
}

public class BookingCancellationTierViewModel
{
    public int? DaysBefore { get; set; }

    public decimal? FeePercent { get; set; }
}

/// <summary>
/// The date picker on a booking product's page, whose fields post with its Add to cart form.
/// </summary>
public class BookingPickerViewModel
{
    public string FormId { get; set; }

    public string Title { get; set; }

    public BookingKind Kind { get; set; }

    public IList<BookingPickerOption> Departures { get; set; } = [];

    public IList<(string Day, IList<BookingPickerOption> Times)> Days { get; set; } = [];

    public IList<BookingOccupancy> Occupancies { get; set; } = [];

    public string MinDate { get; set; }

    public string MaxDate { get; set; }

    public int MinNights { get; set; }

    public int MaxNights { get; set; }

    public string SelectedDate { get; set; }

    public string SelectedEnd { get; set; }

    public bool PricePerPerson { get; set; }

    public bool RequestToBook { get; set; }

    public decimal DepositPercent { get; set; }

    public int BalanceDueDaysBefore { get; set; }

    public IList<BookingCancellationTier> CancellationTiers { get; set; } = [];

    /// <summary>
    /// Gets or sets the most times a time slot can be booked to repeat, or zero when it can't.
    /// </summary>
    public int MaxOccurrences { get; set; }

    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the full dates a shopper can join the waitlist of, or none when the product keeps no waitlist.
    /// </summary>
    public IList<BookingPickerOption> WaitlistDates { get; set; } = [];

    /// <summary>
    /// Gets or sets the people a signed-in shopper can say the places are for.
    /// </summary>
    public IList<(string Value, string Name)> AttendeeChoices { get; set; } = [];

    /// <summary>
    /// Gets or sets the signed token of the waitlist offer the page was opened from, while the offer is open.
    /// </summary>
    public string OfferToken { get; set; }

    /// <summary>
    /// Gets or sets the date the offer is for.
    /// </summary>
    public string OfferDate { get; set; }

    public int OfferPeople { get; set; }

    /// <summary>
    /// Gets or sets when the offer ends, in the shopper's time zone.
    /// </summary>
    public DateTime? OfferExpires { get; set; }
}

/// <summary>
/// A date or time a buyer can pick: its key, how it reads, and what's left.
/// </summary>
public sealed record BookingPickerOption(string Key, string Label, int Remaining, string Price);

public class BookingsIndexViewModel
{
    public string Search { get; set; }

    public BookingStatus? Status { get; set; }

    public bool Upcoming { get; set; }

    [BindNever]
    public AdminListContext<Booking> List { get; set; }
}

public class BookingWaitlistIndexViewModel
{
    public string Search { get; set; }

    public BookingWaitlistStatus? Status { get; set; }

    public string ContentItemId { get; set; }

    public string Date { get; set; }

    /// <summary>
    /// Gets or sets the title of the product the list is narrowed to.
    /// </summary>
    public string ProductTitle { get; set; }

    [BindNever]
    public AdminListContext<BookingWaitlistEntry> List { get; set; }
}

public class BookingDetailViewModel
{
    /// <summary>
    /// The most people of a booking that can be linked to a party: a group, not a crowd.
    /// </summary>
    public const int MaxAttendees = 50;

    /// <summary>
    /// The start of the name each person's party picker posts, followed by the person's number from 0.
    /// </summary>
    public const string AttendeeField = "attendee.";

    public Booking Booking { get; set; }

    public BookingBalance Balance { get; set; }

    public BookingCancellationQuote Cancellation { get; set; }

    /// <summary>
    /// Gets or sets whether a payment of the balance is being processed, so the booking can't be canceled yet.
    /// </summary>
    public bool IsBalanceBeingPaid { get; set; }

    public TimeZoneInfo TimeZone { get; set; }

    public IList<IShape> Travelers { get; set; } = [];

    public string OrderUrl { get; set; }

    /// <summary>
    /// Gets or sets every time of the booking's series, the earliest first, or nothing when it doesn't repeat.
    /// </summary>
    public IList<Booking> Series { get; set; } = [];

    /// <summary>
    /// Gets or sets the times of the series canceling the rest of it from this booking on would cancel.
    /// </summary>
    public IList<Booking> RestOfSeries { get; set; } = [];

    /// <summary>
    /// Gets or sets what canceling the rest of the series now gives back, or <see langword="null"/> when there's no later
    /// time to cancel with it.
    /// </summary>
    public BookingCancellationQuote SeriesCancellation { get; set; }
}

public class BookingDatesViewModel
{
    public string ContentItemId { get; set; }

    public string Title { get; set; }

    public BookingPart Part { get; set; }

    public string Currency { get; set; }

    public IList<BookingSlot> Slots { get; set; } = [];

    /// <summary>
    /// Gets or sets, by date, how many people wait on its waitlist and how many were offered places.
    /// </summary>
    public IReadOnlyDictionary<string, (int Waiting, int Offered)> Waitlist { get; set; } = new Dictionary<string, (int Waiting, int Offered)>();

    public string NewDate { get; set; }

    public string NewTime { get; set; }

    public int? NewCapacity { get; set; }

    public decimal? NewPrice { get; set; }
}

public class BookingCalendarViewModel
{
    public DateOnly Month { get; set; }

    public IDictionary<DateOnly, IList<BookingCalendarEntry>> Days { get; set; } = new Dictionary<DateOnly, IList<BookingCalendarEntry>>();
}

/// <summary>
/// What's on a day of the calendar: a product, when, and how much of it is taken.
/// </summary>
public sealed record BookingCalendarEntry(string ContentItemId, string Title, string Time, int Taken, int Capacity, bool Closed);

public class BookingSearchViewModel
{
    public string From { get; set; }

    public string To { get; set; }

    public int People { get; set; } = 1;

    public bool Searched { get; set; }

    public IList<BookingSearchResult> Results { get; set; } = [];
}

/// <summary>
/// A booking product with room on the dates searched for, and its first date that has.
/// </summary>
public sealed record BookingSearchResult(string ContentItemId, string Title, string Url, string FirstDate, string FirstDateLabel, int Remaining);

public class BookingTravelersViewModel
{
    public IList<(string Title, IList<IShape> Editors)> Bookings { get; set; } = [];

    /// <summary>
    /// Gets or sets, for each booking in <see cref="Bookings"/>, the name of each traveler's "who is this" choice and the
    /// party chosen, as <c>Kind:Id</c>.
    /// </summary>
    public IList<IList<(string Name, string Selected)>> AttendeeFields { get; set; } = [];

    /// <summary>
    /// Gets or sets the people a signed-in buyer can say a traveler is, or none.
    /// </summary>
    public IList<(string Value, string Name)> AttendeeChoices { get; set; } = [];
}

public class BookingTravelerData
{
    public JsonObject Content { get; set; }
}
