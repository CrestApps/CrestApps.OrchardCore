using CrestApps.OrchardCore.Bookings.Models;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// What to find with <see cref="IBookingStore.PageAsync"/>.
/// </summary>
public sealed class BookingQuery
{
    /// <summary>
    /// Gets or sets the start of a buyer's name or a product's title to find.
    /// </summary>
    public string Search { get; set; }

    public BookingStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets whether only bookings from today on are listed, the soonest first.
    /// </summary>
    public bool Upcoming { get; set; }

    public DateTime? FromUtc { get; set; }

    public DateTime? ToUtc { get; set; }

    public string ContentItemId { get; set; }
}
