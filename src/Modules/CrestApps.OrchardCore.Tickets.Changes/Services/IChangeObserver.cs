using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// Hears that a change moved to another state, after the ticket is saved: workflows and the change calendar.
/// </summary>
public interface IChangeObserver
{
    /// <summary>
    /// Called after a change moved.
    /// </summary>
    /// <param name="ticket">The change's ticket.</param>
    /// <param name="from">The state it left.</param>
    /// <param name="to">The state it is in.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task StateChangedAsync(ContentItem ticket, ChangeState from, ChangeState to, CancellationToken cancellationToken = default);
}
