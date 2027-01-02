namespace CrestApps.OrchardCore.Inventory.Suppliers;

/// <summary>
/// One row of the price list editor, saved or the add button's template (key <c>__KEY__</c>).
/// </summary>
/// <param name="Prefix">The name of the list's fields.</param>
/// <param name="Key">The row's key.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor.</param>
public sealed record SupplierPriceRowEditor(string Prefix, string Key, SupplierPriceRow Row, SupplierPriceListEditViewModel Editor);
