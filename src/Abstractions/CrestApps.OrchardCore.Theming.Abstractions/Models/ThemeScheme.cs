using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Theming.Models;

/// <summary>
/// A color scheme of the site's front-end theme: a name and four colors, from which every color of the theme is worked
/// out, light and dark, and the typography and shape of its pages. The optional settings fine tune what is worked out.
/// </summary>
public sealed class ThemeScheme : CatalogItem, INameAwareModel, IAuditedModel, ICloneable<ThemeScheme>
{
    /// <summary>
    /// Gets or sets the unique name visitors see in the scheme picker.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the place of the scheme in the picker, lowest first.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// Gets or sets whether pages use the scheme until a visitor picks another one. Exactly one scheme is the default.
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>
    /// Gets or sets the color of buttons and links, as <c>#rrggbb</c>.
    /// </summary>
    public string Primary { get; set; }

    /// <summary>
    /// Gets or sets the color of headings and of the navigation bar, as <c>#rrggbb</c>.
    /// </summary>
    public string Deep { get; set; }

    /// <summary>
    /// Gets or sets the darkest color, which others are darkened toward, as <c>#rrggbb</c>.
    /// </summary>
    public string Ink { get; set; }

    /// <summary>
    /// Gets or sets the color of links and highlights on dark surfaces, as <c>#rrggbb</c>.
    /// </summary>
    public string Accent { get; set; }

    /// <summary>
    /// Gets or sets whether the navigation bar is light with dark text in light mode, rather than dark on the scheme's
    /// colors. It is always dark in dark mode.
    /// </summary>
    public bool LightNavbar { get; set; }

    /// <summary>
    /// Gets or sets the hue of the page, borders and dark surfaces, 0 to 360; the deep color's when empty.
    /// </summary>
    public double? Hue { get; set; }

    /// <summary>
    /// Gets or sets how colorful the page, borders and dark surfaces are, 0 (gray) to 1; worked out from the deep color
    /// when empty.
    /// </summary>
    public double? Saturation { get; set; }

    /// <summary>
    /// Gets or sets the color of text on the primary color, as <c>#rrggbb</c>; white, or dark on a light primary color,
    /// when empty.
    /// </summary>
    public string OnPrimary { get; set; }

    /// <summary>
    /// Gets or sets the color of the page in light mode, as <c>#rrggbb</c>; a pale tone of the hue when empty.
    /// </summary>
    public string Page { get; set; }

    /// <summary>
    /// Gets or sets the color both ends of the page's gradient are tinted with in light mode, as <c>#rrggbb</c>; the
    /// page has no gradient when empty.
    /// </summary>
    public string Tint { get; set; }

    /// <summary>
    /// Gets or sets the color both ends of the page's gradient are tinted with in dark mode, as <c>#rrggbb</c>; the page
    /// has no gradient when empty.
    /// </summary>
    public string TintDark { get; set; }

    /// <summary>
    /// Gets or sets the font of the text: <c>system</c>, or font families separated by commas, such as
    /// <c>Georgia, serif</c>; the visitor's system font when empty.
    /// </summary>
    public string FontFamily { get; set; }

    /// <summary>
    /// Gets or sets the font of headings, written like <see cref="FontFamily"/>; the font of the text when empty.
    /// </summary>
    public string HeadingFontFamily { get; set; }

    /// <summary>
    /// Gets or sets the scale of the text, 0.875 (14 pixels) to 1.125 (18 pixels); 1 (16 pixels) when empty.
    /// </summary>
    public double? FontScale { get; set; }

    /// <summary>
    /// Gets or sets the scale of the corner radii, 0 (square) to 1.5 (round); 1 when empty.
    /// </summary>
    public double? RadiusScale { get; set; }

    /// <summary>
    /// Gets or sets the scale of the spacing of controls, lists and tables, 0.75 (compact) to 1.25 (comfortable); 1 when
    /// empty.
    /// </summary>
    public double? Density { get; set; }

    /// <summary>
    /// Gets or sets the maximum width of the page's content in pixels, 960 to 2560; Bootstrap's container widths when
    /// empty.
    /// </summary>
    public int? ContentWidth { get; set; }

    /// <summary>
    /// Gets or sets when the scheme was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the scheme was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets the user name of who created the scheme.
    /// </summary>
    public string Author { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who created the scheme.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Creates a copy of the scheme, id included.
    /// </summary>
    /// <returns>The copy.</returns>
    public ThemeScheme Clone()
        => new()
        {
            ItemId = ItemId,
            Name = Name,
            Position = Position,
            IsDefault = IsDefault,
            Primary = Primary,
            Deep = Deep,
            Ink = Ink,
            Accent = Accent,
            LightNavbar = LightNavbar,
            Hue = Hue,
            Saturation = Saturation,
            OnPrimary = OnPrimary,
            Page = Page,
            Tint = Tint,
            TintDark = TintDark,
            FontFamily = FontFamily,
            HeadingFontFamily = HeadingFontFamily,
            FontScale = FontScale,
            RadiusScale = RadiusScale,
            Density = Density,
            ContentWidth = ContentWidth,
            CreatedUtc = CreatedUtc,
            ModifiedUtc = ModifiedUtc,
            Author = Author,
            OwnerId = OwnerId,
        };
}
