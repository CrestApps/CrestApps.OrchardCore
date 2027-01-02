using System.Security.Claims;
using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// The one rule for who sees which purchase requisition (the record family's scope filter): someone who manages
/// requisitions sees and changes every one; someone who may only request purchases sees and changes their own drafts.
/// Every list, data set, record source and workflow task of requisitions goes through it.
/// </summary>
public interface IPurchaseRequisitionAccessService
{
    /// <summary>
    /// Tells whether a user may see a requisition.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="requisition">The requisition.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the user may see it.</returns>
    Task<bool> CanViewAsync(ClaimsPrincipal user, PurchaseRequisition requisition, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells whether a user may change a requisition: purchasing any open one, the person who asked their own draft.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="requisition">The requisition.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the user may change it.</returns>
    Task<bool> CanEditAsync(ClaimsPrincipal user, PurchaseRequisition requisition, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives the requisitions a user may see, as a scope <see cref="PurchaseRequisitionScopeFilter"/> turns into a
    /// query filter.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope, or <see langword="null"/> when the user may see none.</returns>
    Task<PurchaseRequisitionScope> ApplyScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);
}
