using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using OrchardCore.ContentManagement.Handlers;

namespace CrestApps.OrchardCore.Inventory.Suppliers;

/// <summary>
/// Deletes a supplier's price list with its account.
/// </summary>
internal sealed class SupplierPriceListContentHandler : ContentPartHandler<SupplierPart>
{
    private readonly SupplierPriceListStore _lists;

    public SupplierPriceListContentHandler(SupplierPriceListStore lists)
    {
        _lists = lists;
    }

    public override async Task RemovedAsync(RemoveContentContext context, SupplierPart part)
    {
        if (!context.NoActiveVersionLeft || await _lists.FindBySupplierAsync(context.ContentItem.ContentItemId) is not { } list)
        {
            return;
        }

        await _lists.DeleteAsync(list);
    }
}
