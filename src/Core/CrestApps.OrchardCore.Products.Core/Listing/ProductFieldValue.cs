namespace CrestApps.OrchardCore.Products.Core.Listing;

/// <summary>
/// What one field a store added to its product type holds on a product.
/// </summary>
/// <param name="Name">The field's technical name, such as <c>SupplierPack</c>.</param>
/// <param name="Label">The field's name as people read it, such as "Units per supplier pack".</param>
/// <param name="Value">A number for a number field, <see langword="true"/> or <see langword="false"/> for a yes-or-no field, and text for the others.</param>
public sealed record ProductFieldValue(string Name, string Label, object Value);
