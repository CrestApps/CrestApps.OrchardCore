using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Theming.ViewModels;

/// <summary>
/// The fields of the color scheme editor.
/// </summary>
public class ThemeSchemeViewModel
{
    /// <summary>
    /// Gets or sets the name visitors see in the picker.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the place of the scheme in the picker.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// Gets or sets whether the navigation bar is light in light mode.
    /// </summary>
    public bool LightNavbar { get; set; }

    /// <summary>
    /// Gets or sets the primary color.
    /// </summary>
    public string Primary { get; set; }

    /// <summary>
    /// Gets or sets the deep color.
    /// </summary>
    public string Deep { get; set; }

    /// <summary>
    /// Gets or sets the ink color.
    /// </summary>
    public string Ink { get; set; }

    /// <summary>
    /// Gets or sets the accent color.
    /// </summary>
    public string Accent { get; set; }

    /// <summary>
    /// Gets or sets the hue of surfaces.
    /// </summary>
    public double? Hue { get; set; }

    /// <summary>
    /// Gets or sets the saturation of surfaces.
    /// </summary>
    public double? Saturation { get; set; }

    /// <summary>
    /// Gets or sets the color of text on the primary color.
    /// </summary>
    public string OnPrimary { get; set; }

    /// <summary>
    /// Gets or sets the page color of light mode.
    /// </summary>
    public string Page { get; set; }

    /// <summary>
    /// Gets or sets the page tint of light mode.
    /// </summary>
    public string Tint { get; set; }

    /// <summary>
    /// Gets or sets the page tint of dark mode.
    /// </summary>
    public string TintDark { get; set; }

    /// <summary>
    /// Gets or sets the font of the text.
    /// </summary>
    public string FontFamily { get; set; }

    /// <summary>
    /// Gets or sets the font of headings.
    /// </summary>
    public string HeadingFontFamily { get; set; }

    /// <summary>
    /// Gets or sets the scale of the text.
    /// </summary>
    public double? FontScale { get; set; }

    /// <summary>
    /// Gets or sets the scale of the corner radii.
    /// </summary>
    public double? RadiusScale { get; set; }

    /// <summary>
    /// Gets or sets the scale of the spacing.
    /// </summary>
    public double? Density { get; set; }

    /// <summary>
    /// Gets or sets the maximum width of the content.
    /// </summary>
    public int? ContentWidth { get; set; }

    /// <summary>
    /// Gets or sets the font sizes offered.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> FontScaleOptions { get; set; }

    /// <summary>
    /// Gets or sets the corners offered.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> RadiusScaleOptions { get; set; }

    /// <summary>
    /// Gets or sets the densities offered.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> DensityOptions { get; set; }

    /// <summary>
    /// Gets or sets the content widths offered.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> ContentWidthOptions { get; set; }
}
