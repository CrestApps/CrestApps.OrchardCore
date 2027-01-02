using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Models;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// Knows who runs the child tenants that belong to the records of a module, such as the buyer of a subscription, and which
/// page of the parent tenant they need when their child tenant is offline. The page the host shows at the address of a
/// suspended child tenant leads there. Register it with <c>AddScoped&lt;IChildTenantOwnerPageProvider, T&gt;()</c>.
/// </summary>
public interface IChildTenantOwnerPageProvider
{
    /// <summary>
    /// Finds the page for a signed-in user.
    /// </summary>
    /// <param name="owner">The record the child tenant belongs to.</param>
    /// <param name="user">The signed-in user of the parent tenant.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The page, or <see langword="null"/> when the record is of another module or is not this user's.</returns>
    Task<ChildTenantOwnerPage> FindAsync(RecordRef owner, ClaimsPrincipal user, CancellationToken cancellationToken = default);
}
