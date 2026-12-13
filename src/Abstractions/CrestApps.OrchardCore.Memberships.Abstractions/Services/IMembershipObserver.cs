using CrestApps.OrchardCore.Memberships.Models;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// Hears what happens to memberships, such as to tell the buyer, award points for a visit or sync another system.
/// Register one as a scoped <see cref="IMembershipObserver"/>; every one is called.
/// </summary>
public interface IMembershipObserver
{
    /// <summary>
    /// Called when a membership is about to end, its <see cref="Membership.ReminderDays"/> before its end date. The
    /// Notifications feature tells its buyer.
    /// </summary>
    /// <param name="membership">The membership.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task RenewalDueAsync(Membership membership, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when one of a membership's people checks in.
    /// </summary>
    /// <param name="membership">The membership, with the visit counted.</param>
    /// <param name="visit">The visit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task CheckedInAsync(Membership membership, MembershipVisit visit, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
