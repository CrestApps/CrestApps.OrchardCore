using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.ViewModels;

/// <summary>
/// A meter row of the asset type editor.
/// </summary>
public class MeterEditModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the unit.
    /// </summary>
    public string Unit { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it only goes up.
    /// </summary>
    public bool Cumulative { get; set; } = true;
}
