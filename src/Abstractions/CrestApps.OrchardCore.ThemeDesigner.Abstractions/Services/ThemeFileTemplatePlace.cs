namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A theme or module whose template files can be listed, or all the modules that are on.
/// </summary>
public sealed class ThemeFileTemplatePlace
{
    /// <summary>
    /// Gets or sets the value that names it in an address.
    /// </summary>
    public string Value { get; set; }

    /// <summary>
    /// Gets or sets the name people see.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the heading it is listed under: the themes or the features.
    /// </summary>
    public string Group { get; set; }
}
