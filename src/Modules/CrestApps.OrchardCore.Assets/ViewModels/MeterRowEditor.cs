using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.ViewModels;

/// <summary>
/// A meter row of the asset type editor, as one row of its repeater.
/// </summary>
/// <param name="Prefix">The list's field name.</param>
/// <param name="Key">The row's key, or <c>__KEY__</c> in the repeater's template.</param>
/// <param name="Row">The row.</param>
public sealed record MeterRowEditor(string Prefix, string Key, MeterEditModel Row);
