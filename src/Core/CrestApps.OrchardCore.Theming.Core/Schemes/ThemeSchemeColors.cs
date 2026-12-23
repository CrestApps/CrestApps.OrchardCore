namespace CrestApps.OrchardCore.Theming.Core.Schemes;

/// <summary>
/// The colors of a scheme in one color mode, worked out by <see cref="ThemeSchemePalette"/>. Text and the borders of
/// controls are already raised to the contrast of WCAG 2.2 AA against every surface in <see cref="Surfaces"/>.
/// </summary>
/// <remarks>Derived from Orchard Core's TheAdmin theme, see THIRD-PARTY-NOTICES.md.</remarks>
public sealed class ThemeSchemeColors
{
    /// <summary>
    /// Gets the primary color, darkened when needed so <see cref="ThemeSchemePalette.OnPrimary"/> reads on it.
    /// </summary>
    public ThemeColor Primary { get; init; }

    /// <summary>
    /// Gets the primary color under the pointer.
    /// </summary>
    public ThemeColor PrimaryHover { get; init; }

    /// <summary>
    /// Gets the primary color while pressed.
    /// </summary>
    public ThemeColor PrimaryActive { get; init; }

    /// <summary>
    /// Gets a faint tone of the primary color, for the background of highlighted items.
    /// </summary>
    public ThemeColor PrimarySubtle { get; init; }

    /// <summary>
    /// Gets the border of highlighted items.
    /// </summary>
    public ThemeColor PrimaryBorderSubtle { get; init; }

    /// <summary>
    /// Gets the text of highlighted items.
    /// </summary>
    public ThemeColor PrimaryEmphasis { get; init; }

    /// <summary>
    /// Gets the color of links and focus rings.
    /// </summary>
    public ThemeColor Link { get; init; }

    /// <summary>
    /// Gets the color of links under the pointer.
    /// </summary>
    public ThemeColor LinkHover { get; init; }

    /// <summary>
    /// Gets the background of the page.
    /// </summary>
    public ThemeColor Page { get; init; }

    /// <summary>
    /// Gets the start of the page's gradient, or <see langword="null"/> for a plain page.
    /// </summary>
    public ThemeColor? PageTintStart { get; init; }

    /// <summary>
    /// Gets the background of menus, dialogs and fields.
    /// </summary>
    public ThemeColor Surface { get; init; }

    /// <summary>
    /// Gets the background of cards, which stands out from the page.
    /// </summary>
    public ThemeColor Card { get; init; }

    /// <summary>
    /// Gets a quieter surface, such as the footer of the page.
    /// </summary>
    public ThemeColor SurfaceMuted { get; init; }

    /// <summary>
    /// Gets the background of secondary elements, such as an input group's text.
    /// </summary>
    public ThemeColor SecondaryBackground { get; init; }

    /// <summary>
    /// Gets the color of body text.
    /// </summary>
    public ThemeColor Text { get; init; }

    /// <summary>
    /// Gets the color of headings.
    /// </summary>
    public ThemeColor Heading { get; init; }

    /// <summary>
    /// Gets the color of secondary text and hints.
    /// </summary>
    public ThemeColor Muted { get; init; }

    /// <summary>
    /// Gets the color of text about errors and what can't be undone.
    /// </summary>
    public ThemeColor Danger { get; init; }

    /// <summary>
    /// Gets the color of text about success.
    /// </summary>
    public ThemeColor Success { get; init; }

    /// <summary>
    /// Gets the color of text about warnings.
    /// </summary>
    public ThemeColor Warning { get; init; }

    /// <summary>
    /// Gets the color of text about notes.
    /// </summary>
    public ThemeColor Info { get; init; }

    /// <summary>
    /// Gets the color of code in text.
    /// </summary>
    public ThemeColor Code { get; init; }

    /// <summary>
    /// Gets the color of borders and dividers.
    /// </summary>
    public ThemeColor Border { get; init; }

    /// <summary>
    /// Gets the border of fields and check boxes.
    /// </summary>
    public ThemeColor ControlBorder { get; init; }

    /// <summary>
    /// Gets the background of the navigation bar.
    /// </summary>
    public ThemeColor Navbar { get; init; }

    /// <summary>
    /// Gets the brand, the current page and pointed links in the navigation bar.
    /// </summary>
    public ThemeColor NavbarStrong { get; init; }

    /// <summary>
    /// Gets the links of the navigation bar.
    /// </summary>
    public ThemeColor NavbarText { get; init; }

    /// <summary>
    /// Gets the line under the navigation bar.
    /// </summary>
    public ThemeColor NavbarBorder { get; init; }

    /// <summary>
    /// Gets every surface text is checked against.
    /// </summary>
    public IReadOnlyList<ThemeColor> Surfaces { get; init; } = [];
}
