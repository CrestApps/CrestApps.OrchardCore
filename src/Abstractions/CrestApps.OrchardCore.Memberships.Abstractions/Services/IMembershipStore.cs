using CrestApps.Core.Services;
using CrestApps.OrchardCore.Memberships.Models;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// The memberships, in their own collection.
/// </summary>
public interface IMembershipStore : ICatalog<Membership>
{
    /// <summary>
    /// Lists the memberships a user bought, newest first.
    /// </summary>
    Task<IReadOnlyList<Membership>> ListByUserAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the memberships a user bought or is one of the people of (a member linked to their user), newest first.
    /// </summary>
    Task<IReadOnlyList<Membership>> ListByPersonAsync(string userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Membership>> ListByOrderAsync(string userId, string orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the membership whose buyer or member has a card.
    /// </summary>
    /// <param name="cardNumber">The card number, as stored.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The membership, or <see langword="null"/> when no card has the number.</returns>
    Task<Membership> FindByCardAsync(string cardNumber, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists active memberships that ended before <paramref name="utcNow"/>.
    /// </summary>
    Task<IReadOnlyList<Membership>> ListEndedAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists active memberships whose buyer is due a renewal reminder by <paramref name="utcNow"/> and wasn't sent one.
    /// </summary>
    Task<IReadOnlyList<Membership>> ListRenewalDueAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default);

    Task<(int Count, IReadOnlyList<Membership> Memberships)> PageAsync(string search, MembershipStatus? status, int skip, int take, CancellationToken cancellationToken = default);
}
