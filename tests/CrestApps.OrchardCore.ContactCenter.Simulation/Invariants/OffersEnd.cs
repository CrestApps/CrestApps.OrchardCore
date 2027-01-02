using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// An open offer ends soon after it expired, and no work is offered or given to two agents.
/// </summary>
public sealed class OffersEnd : ICallInvariant
{
    private static readonly TimeSpan _bound = TimeSpan.FromSeconds(120);

    /// <inheritdoc/>
    public string Id => "I5";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        foreach (var offer in view.Reservations.Where(offer => offer.Status == ReservationStatus.Pending && view.NowUtc - offer.ExpiresUtc > _bound))
        {
            yield return $"An offer to {offer.AgentId} that expired at {offer.ExpiresUtc:HH:mm:ss} is still open.";
        }

        foreach (var twice in view.Reservations.Where(offer => offer.Status == ReservationStatus.Pending).GroupBy(offer => offer.ActivityItemId).Where(group => group.Count() > 1))
        {
            yield return $"The same work is offered to {string.Join(" and ", twice.Select(offer => offer.AgentId).Order(StringComparer.Ordinal))}.";
        }
    }
}
