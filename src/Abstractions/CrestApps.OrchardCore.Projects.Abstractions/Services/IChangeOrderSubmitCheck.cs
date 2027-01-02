using System.Security.Claims;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Finds what keeps a draft change order from being submitted, such as an approval policy that leaves nobody to decide it.
/// <see cref="IChangeOrderService"/> asks every check under the project's lock, before the change order moves. Register one
/// with <c>services.AddChangeOrderSubmitCheck&lt;T&gt;()</c>.
/// </summary>
public interface IChangeOrderSubmitCheck
{
    /// <summary>
    /// Finds why a change order can't be submitted now.
    /// </summary>
    /// <param name="project">Its project.</param>
    /// <param name="changeOrder">The change order, still a draft.</param>
    /// <param name="requester">Who submits it, or <see langword="null"/> when a workflow does.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, or <see langword="null"/> when this check lets it be submitted.</returns>
    Task<string> GetBlockerAsync(Project project, ChangeOrder changeOrder, ClaimsPrincipal requester, CancellationToken cancellationToken = default);
}
