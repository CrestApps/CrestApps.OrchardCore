using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Builds the drop-down a supplier is chosen on.
/// </summary>
public static class SupplierSelectListExtensions
{
    /// <summary>
    /// Lists the suppliers as the choices of a drop-down.
    /// </summary>
    /// <param name="suppliers">The suppliers, or <see langword="null"/> while the Suppliers feature is off.</param>
    /// <param name="selectedId">The account of the supplier chosen now, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The choices.</returns>
    public static async Task<List<SelectListItem>> GetSelectListAsync(this ISupplierDirectory suppliers, string selectedId = null, CancellationToken cancellationToken = default)
        => suppliers is null
            ? []
            : [.. (await suppliers.ListAsync(cancellationToken)).Select(supplier => new SelectListItem(supplier.Name, supplier.AccountId, supplier.AccountId == selectedId))];
}
