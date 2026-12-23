namespace CrestApps.OrchardCore.Testing.Playwright;

/// <summary>
/// A screen a page is checked at.
/// </summary>
/// <param name="Name">The viewport's name, used in screenshot file names and test output.</param>
/// <param name="Width">The width in CSS pixels.</param>
/// <param name="Height">The height in CSS pixels.</param>
/// <param name="IsMobile">Whether the browser behaves as a phone: a mobile user agent, the meta viewport and touch.</param>
public sealed record Viewport(string Name, int Width, int Height, bool IsMobile)
{
    /// <summary>
    /// A laptop screen.
    /// </summary>
    public static Viewport Desktop { get; } = new("desktop", 1366, 900, IsMobile: false);

    /// <summary>
    /// A phone screen, the narrowest every page must work at.
    /// </summary>
    public static Viewport Phone { get; } = new("phone", 375, 812, IsMobile: true);

    /// <summary>
    /// Gets the viewports every page is checked at.
    /// </summary>
    public static IReadOnlyList<Viewport> All { get; } = [Desktop, Phone];

    /// <summary>
    /// Returns a viewport by its name.
    /// </summary>
    /// <param name="name">The name, such as <c>desktop</c> or <c>phone</c>.</param>
    /// <returns>The viewport.</returns>
    public static Viewport Named(string name)
        => All.FirstOrDefault(viewport => string.Equals(viewport.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"No viewport '{name}'.", nameof(name));

    /// <inheritdoc/>
    public override string ToString() => Name;
}
