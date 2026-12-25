using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Inventory.Drivers;

/// <summary>
/// The Purchasing card of a product's inventory settings: the supplier it is usually bought from (with suppliers as
/// accounts), whether its units are tracked by serial number or lot (with Serial and Lot Tracking), and the asset type a
/// delivered serialized unit becomes (with Assets). The card shows only what the enabled features use.
/// </summary>
internal sealed class InventoryPartPurchasingDisplayDriver : ContentPartDisplayDriver<InventoryPart>
{
    private static readonly LocalizationSource _purchasingSource = LocalizationSource.Create<InventoryPartPurchasingDisplayDriver>("Purchasing");

    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    public InventoryPartPurchasingDisplayDriver(IServiceProvider serviceProvider, IStringLocalizer<InventoryPartPurchasingDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(InventoryPart part, BuildPartEditorContext context)
        => Initialize<InventoryPartPurchasingViewModel>("InventoryPartPurchasing_Edit", async model =>
        {
            model.PreferredSupplierAccountId = part.PreferredSupplierAccountId;
            model.Tracking = part.Tracking;
            model.AssetTypeId = part.AssetTypeId;

            if (_serviceProvider.GetService<ISupplierDirectory>() is { } suppliers)
            {
                model.Suppliers = [.. (await suppliers.ListAsync()).Select(supplier => new SelectListItem(supplier.Name, supplier.AccountId, supplier.AccountId == part.PreferredSupplierAccountId))];
                model.ShowSuppliers = true;
            }

            model.ShowTracking = _serviceProvider.GetServices<IStockUnitTracker>().Any();

            if (_serviceProvider.GetService<AssetTypeStore>() is { } assetTypes)
            {
                model.AssetTypes = [.. (await assetTypes.PageAsync(0, 200)).Items.Select(type => new SelectListItem(type.Name, type.ItemId, type.ItemId == part.AssetTypeId))];
                model.ShowAssetTypes = true;
            }
        })
        .RenderWhen(() => Task.FromResult(_serviceProvider.GetService<ISupplierDirectory>() is not null || _serviceProvider.GetServices<IStockUnitTracker>().Any()))
        .Location(l => l.Zone("Parts", "2").Card(_purchasingSource, "20"));

    public override async Task<IDisplayResult> UpdateAsync(InventoryPart part, UpdatePartEditorContext context)
    {
        var model = new InventoryPartPurchasingViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (_serviceProvider.GetService<ISupplierDirectory>() is { } suppliers)
        {
            part.PreferredSupplierAccountId = string.IsNullOrWhiteSpace(model.PreferredSupplierAccountId) || await suppliers.FindAsync(model.PreferredSupplierAccountId) is null
                ? null
                : model.PreferredSupplierAccountId.Trim();
        }

        if (_serviceProvider.GetServices<IStockUnitTracker>().Any() && Enum.IsDefined(model.Tracking))
        {
            part.Tracking = model.Tracking;
        }

        if (_serviceProvider.GetService<AssetTypeStore>() is not null)
        {
            part.AssetTypeId = string.IsNullOrWhiteSpace(model.AssetTypeId) ? null : model.AssetTypeId.Trim();
        }

        return Edit(part, context);
    }
}

/// <summary>
/// The Purchasing card of a product's inventory settings.
/// </summary>
public class InventoryPartPurchasingViewModel
{
    public string PreferredSupplierAccountId { get; set; }

    public StockTracking Tracking { get; set; }

    public string AssetTypeId { get; set; }

    [BindNever]
    public bool ShowSuppliers { get; set; }

    [BindNever]
    public bool ShowTracking { get; set; }

    [BindNever]
    public bool ShowAssetTypes { get; set; }

    [BindNever]
    public IReadOnlyList<SelectListItem> Suppliers { get; set; } = [];

    [BindNever]
    public IReadOnlyList<SelectListItem> AssetTypes { get; set; } = [];
}
