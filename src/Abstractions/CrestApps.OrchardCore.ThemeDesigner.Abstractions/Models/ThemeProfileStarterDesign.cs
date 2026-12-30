namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// The starter design a profile was made from, so it can be applied again with other values without losing what someone
/// changed since.
/// </summary>
public sealed class ThemeProfileStarterDesign
{
    /// <summary>
    /// Gets or sets the name of the design.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the values it was applied with.
    /// </summary>
    public ThemeStarterDesignSettings Settings { get; set; } = new();

    /// <summary>
    /// Gets or sets the hash of each item as the design made it, by <see cref="Services.ThemeProfileContent.GetKey"/>.
    /// </summary>
    public Dictionary<string, string> Items { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
