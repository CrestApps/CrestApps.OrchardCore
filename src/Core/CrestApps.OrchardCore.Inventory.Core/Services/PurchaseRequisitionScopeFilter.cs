using System.Linq.Expressions;
using CrestApps.OrchardCore.Inventory.Core.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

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
