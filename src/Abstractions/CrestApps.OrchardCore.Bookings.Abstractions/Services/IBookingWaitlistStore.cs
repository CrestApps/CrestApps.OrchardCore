using CrestApps.Core.Services;
using CrestApps.OrchardCore.Bookings.Models;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// Reads and saves the people waiting for places on full departure dates.
/// </summary>
public interface IBookingWaitlistStore : ICatalog<BookingWaitlistEntry>
{
    /// <summary>
    /// Lists the entries still waiting or offered places for dates of a product, the first to join first.
    /// </summary>
    /// <param name="contentItemId">The booking product.</param>
    /// <param name="slotKeys">The dates.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries.</returns>
    Task<IReadOnlyList<BookingWaitlistEntry>> ListOpenAsync(string contentItemId, IEnumerable<string> slotKeys, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the offers that ended before <paramref name="utcNow"/>, the oldest first.
    /// </summary>
    /// <param name="utcNow">The time now.</param>
    /// <param name="take">The most to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries.</returns>
    Task<IReadOnlyList<BookingWaitlistEntry>> ListExpiredOffersAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the entries still waiting, the first to join first: those for dates that started before
    /// <paramref name="utcNow"/> are done waiting, and the others may be offered places.
    /// </summary>
    /// <param name="take">The most to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries.</returns>
    Task<IReadOnlyList<BookingWaitlistEntry>> ListWaitingAsync(int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the entries still waiting and offered places for each date of a product.
    /// </summary>
    /// <param name="contentItemId">The booking product.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>By date, how many entries wait and how many were offered places.</returns>
    Task<IReadOnlyDictionary<string, (int Waiting, int Offered)>> CountOpenAsync(string contentItemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pages through the entries the admin list shows.
    /// </summary>
    /// <param name="query">What to find.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many there are, and the page.</returns>
    Task<(int Count, IReadOnlyList<BookingWaitlistEntry> Entries)> PageAsync(BookingWaitlistQuery query, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the entries of a person, found by their user ids and e-mail addresses, for a privacy request.
    /// </summary>
    /// <param name="userIds">The person's user ids.</param>
    /// <param name="emails">The person's e-mail addresses.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries.</returns>
    Task<IReadOnlyList<BookingWaitlistEntry>> ListForPersonAsync(IEnumerable<string> userIds, IEnumerable<string> emails, CancellationToken cancellationToken = default);
}

/// <summary>
/// What to find with <see cref="IBookingWaitlistStore.PageAsync"/>.
/// </summary>
public sealed class BookingWaitlistQuery
{
    /// <summary>
    /// Gets or sets the start of a name, an e-mail address or a product's title to find.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status to list, or <see langword="null"/> for the entries still waiting or offered places.
    /// </summary>
    public BookingWaitlistStatus? Status { get; set; }

    public string ContentItemId { get; set; }

    public string SlotKey { get; set; }
}
