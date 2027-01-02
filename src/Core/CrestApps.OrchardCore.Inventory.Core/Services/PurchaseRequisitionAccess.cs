using System.Linq.Expressions;
using System.Security.Claims;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.AspNetCore.Authorization;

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

/// <summary>
/// The purchase requisitions a user may see.
/// </summary>
/// <param name="All">Whether every requisition.</param>
/// <param name="OwnerId">Otherwise, the user whose own requisitions.</param>
public sealed record PurchaseRequisitionScope(bool All, string OwnerId);

/// <summary>
/// Turns a <see cref="PurchaseRequisitionScope"/> into a filter on the requisition index, so it runs in SQL.
/// </summary>
public static class PurchaseRequisitionScopeFilter
{
    /// <summary>
    /// Returns the filter of a scope.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The filter.</returns>
    public static Expression<Func<PurchaseRequisitionIndex, bool>> ToPredicate(PurchaseRequisitionScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (scope.All)
        {
            return index => true;
        }

        var ownerId = scope.OwnerId ?? string.Empty;

        return index => index.OwnerId == ownerId;
    }
}

/// <summary>
/// The default <see cref="IPurchaseRequisitionAccessService"/>, by the procurement permissions.
/// </summary>
public sealed class PurchaseRequisitionAccessService : IPurchaseRequisitionAccessService
{
    private readonly IAuthorizationService _authorizationService;

    public PurchaseRequisitionAccessService(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    public async Task<bool> CanViewAsync(ClaimsPrincipal user, PurchaseRequisition requisition, CancellationToken cancellationToken = default)
    {
        if (user is null || requisition is null)
        {
            return false;
        }

        var scope = await ApplyScopeAsync(user, cancellationToken);

        return scope is not null && (scope.All || string.Equals(requisition.OwnerId, scope.OwnerId, StringComparison.Ordinal));
    }

    public async Task<bool> CanEditAsync(ClaimsPrincipal user, PurchaseRequisition requisition, CancellationToken cancellationToken = default)
    {
        if (user is null || requisition is null || requisition.IsClosed)
        {
            return false;
        }

        if (await _authorizationService.AuthorizeAsync(user, ProcurementPermissions.ManageRequisitions))
        {
            return true;
        }

        return requisition.IsDraft &&
            await _authorizationService.AuthorizeAsync(user, ProcurementPermissions.RequestPurchases) &&
            string.Equals(requisition.OwnerId, UserIdOf(user), StringComparison.Ordinal);
    }

    public async Task<PurchaseRequisitionScope> ApplyScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (user is null)
        {
            return null;
        }

        if (await _authorizationService.AuthorizeAsync(user, ProcurementPermissions.ManageRequisitions))
        {
            return new PurchaseRequisitionScope(true, null);
        }

        var userId = UserIdOf(user);

        return !string.IsNullOrEmpty(userId) && await _authorizationService.AuthorizeAsync(user, ProcurementPermissions.RequestPurchases)
            ? new PurchaseRequisitionScope(false, userId)
            : null;
    }

    private static string UserIdOf(ClaimsPrincipal user)
        => user.FindFirstValue(ClaimTypes.NameIdentifier);
}
