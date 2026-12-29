using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What a change does to one item.
/// </summary>
public sealed class ThemeProfileChange
{
    /// <summary>
    /// Gets or sets the identifier of the item.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the kind of the item.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the name of the item.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what happens to it.
    /// </summary>
    public ThemeDesignChangeStatus Status { get; set; }

    /// <summary>
    /// Gets or sets whether the item only leaves out what the site has of its own.
    /// </summary>
    public bool Hidden { get; set; }

    /// <summary>
    /// Gets or sets whether the item that is replaced or taken out only left out what the site has of its own.
    /// </summary>
    public bool WasHidden { get; set; }
}
