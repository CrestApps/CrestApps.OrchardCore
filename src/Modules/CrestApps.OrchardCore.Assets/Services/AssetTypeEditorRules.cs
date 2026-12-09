using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.ViewModels;

namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// How the asset type editor fills its values from a type and writes them back, shared by the Asset Types page and the
/// <c>saveAssetType</c> AI tool: rows without a name are dropped, and the manager's handler checks the rest.
/// </summary>
internal static class AssetTypeEditorRules
{
    /// <summary>
    /// Fills the editor's values from an asset type.
    /// </summary>
    /// <param name="type">The asset type.</param>
    /// <param name="id">The type's ID, or <see langword="null"/> for a new type.</param>
    /// <returns>The editor's values.</returns>
    public static AssetTypeEditViewModel Fill(AssetType type, string id)
        => new()
        {
            Id = id,
            Name = type.Name,
            Category = type.Category,
            Description = type.Description,
            Attributes = [.. (type.Attributes ?? []).Select(attribute => new AssetAttributeEditModel { Name = attribute.Name, Kind = attribute.Kind })],
            Meters = [.. (type.Meters ?? []).Select(meter => new MeterEditModel { Name = meter.Name, Unit = meter.Unit, Cumulative = meter.Cumulative })],
        };

    /// <summary>
    /// Writes the editor's values to an asset type, as a post of the editor does.
    /// </summary>
    /// <param name="type">The asset type.</param>
    /// <param name="form">The editor's values.</param>
    public static void Apply(AssetType type, AssetTypeEditViewModel form)
    {
        type.Name = form.Name?.Trim();
        type.Category = form.Category;
        type.Description = string.IsNullOrWhiteSpace(form.Description) ? null : form.Description.Trim();
        type.Attributes = [.. (form.Attributes ?? []).Where(row => !string.IsNullOrWhiteSpace(row.Name)).Select(row => new AssetAttributeDefinition { Name = row.Name.Trim(), Kind = row.Kind })];
        type.Meters = [.. (form.Meters ?? []).Where(row => !string.IsNullOrWhiteSpace(row.Name)).Select(row => new MeterDefinition { Name = row.Name.Trim(), Unit = string.IsNullOrWhiteSpace(row.Unit) ? null : row.Unit.Trim(), Cumulative = row.Cumulative })];
    }
}
