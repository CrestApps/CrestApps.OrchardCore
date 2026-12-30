namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// The values a starter design is applied with.
/// </summary>
public sealed class ThemeStarterDesignSettings
{
    /// <summary>
    /// Gets or sets the values of the parameters, by name. One that is left out keeps the value it had, or its default.
    /// </summary>
    public Dictionary<string, string> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the sections of the home page. <see langword="null"/> keeps the ones it had, or chooses them from the
    /// lists the site has.
    /// </summary>
    public List<ThemeStarterDesignSection> Sections { get; set; }
}
