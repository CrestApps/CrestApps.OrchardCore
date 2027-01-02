using System.Security.Claims;
using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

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
