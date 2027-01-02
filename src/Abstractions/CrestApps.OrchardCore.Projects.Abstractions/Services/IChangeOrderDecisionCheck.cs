using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Finds what keeps a submitted change order from being approved or rejected, whoever decides it and wherever, such as
/// an approval request that waits for its approvers. <see cref="IChangeOrderService"/> asks every check under the
/// project's lock, so the project's page, the customer's portal and a workflow are held alike. Register one with
/// <c>services.AddChangeOrderDecisionCheck&lt;T&gt;()</c>.
/// </summary>
public interface IChangeOrderDecisionCheck
{
    /// <summary>
    /// Finds why a change order can't be decided now.
    /// </summary>
    /// <param name="changeOrder">The change order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, or <see langword="null"/> when this check lets it be decided.</returns>
    Task<string> GetBlockerAsync(ChangeOrder changeOrder, CancellationToken cancellationToken = default);
}
