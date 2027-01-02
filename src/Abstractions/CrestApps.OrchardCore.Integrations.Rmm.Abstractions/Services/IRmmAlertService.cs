using CrestApps.OrchardCore.Integrations.Rmm.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// Turns alert events into tickets, once per alert key, and solves the ticket when the alert clears and the connection
/// says so; alerts of organizations nobody mapped go to the connection's triage desk.
/// </summary>
public interface IRmmAlertService
{
    /// <summary>
    /// Handles an alert event of a connection.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="alert">The event.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What became of it.</returns>
    Task<RmmAlertResult> HandleAsync(RmmConnection connection, RmmAlertEvent alert, CancellationToken cancellationToken = default);
}
