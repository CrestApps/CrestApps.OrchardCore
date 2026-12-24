using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Theming.Models;

namespace CrestApps.OrchardCore.Theming.Core.Schemes;

/// <summary>
/// Writes the stylesheet of the schemes. Each scheme is a set of <c>--cs-*</c> custom properties under
/// <c>[data-cs-scheme="{id}"]</c>, and another for dark mode. A theme's own stylesheet maps them onto the Bootstrap
/// variables it uses, so the same scheme can also be shown in a preview on an admin page without changing that page.
/// </summary>
/// <remarks>Derived from Orchard Core's TheAdmin theme, see THIRD-PARTY-NOTICES.md.</remarks>
public static partial class ThemeSchemeStylesheet
{
    private const string LightSelector = "[data-bs-theme=\"light\"]";
    private const string DarkSelector = "[data-bs-theme=\"dark\"]";

    /// <summary>
    /// Writes the stylesheet of the given schemes. A scheme with an invalid id or color is left out.
    /// </summary>
    /// <param name="schemes">The schemes.</param>
    /// <returns>The CSS.</returns>
    public static string Build(IEnumerable<ThemeScheme> schemes)
    {
        ArgumentNullException.ThrowIfNull(schemes);

        var css = new StringBuilder();

        foreach (var scheme in schemes)
        {
            if (scheme is null || !IsValidId(scheme.ItemId) || ThemeSchemePalette.Create(scheme) is not { } palette)
            {
                continue;
            }

            var selector = GetSelector(scheme.ItemId);
            var nested = $":not([{ThemingConstants.SchemeAttribute}])";

            // An area of the page with a color mode of its own takes the scheme's colors of that mode, as Bootstrap's own
            // variables do. An area that names a scheme of its own, such as a preview, is left to that scheme.
            AppendRule(css, $"{selector},{selector} {LightSelector}{nested}", [.. GetColors(palette, palette.Light), .. GetShape(scheme)]);
            AppendRule(css, $"{DarkSelector}{selector},{selector} {DarkSelector}{nested}", GetColors(palette, palette.Dark));

            for (var i = 0; i < palette.Swatch.Count; i++)
            {
                css.Append(".cs-scheme-swatch[data-scheme=\"").Append(scheme.ItemId).Append("\"]>span:nth-child(")
                    .Append((i + 1).ToString(CultureInfo.InvariantCulture))
                    .Append("){background-color:").Append(palette.Swatch[i].ToHex()).Append("}\n");
            }
        }

        return css.ToString();
    }

    /// <summary>
    /// The selector of a scheme's rules.
    /// </summary>
    /// <param name="schemeId">The id of the scheme.</param>
    /// <returns>The selector.</returns>
    public static string GetSelector(string schemeId)
        => $"[{ThemingConstants.SchemeAttribute}=\"{schemeId}\"]";

    /// <summary>
    /// Whether an id is safe in a selector: letters, digits and dashes.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <returns><see langword="true"/> when the id can be used.</returns>
    public static bool IsValidId(string id)
        => !string.IsNullOrEmpty(id) && id.Length <= 64 && IdRegex().IsMatch(id);

    /// <summary>
    /// The version of a stylesheet: a short hash of its text.
    /// </summary>
    /// <param name="css">The CSS.</param>
    /// <returns>The first 16 hexadecimal characters of the SHA-256 of the text.</returns>
    public static string ComputeVersion(string css)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(css ?? string.Empty)))[..16];

    private static List<(string Name, string Value)> GetColors(ThemeSchemePalette palette, ThemeSchemeColors colors)
    {
        var tokens = new List<(string, string)>();

        AddWithRgb("primary", colors.Primary);
        Add("primary-hover", colors.PrimaryHover);
        Add("primary-active", colors.PrimaryActive);
        Add("primary-subtle", colors.PrimarySubtle);
        Add("primary-border-subtle", colors.PrimaryBorderSubtle);
        Add("primary-emphasis", colors.PrimaryEmphasis);
        Add("on-primary", palette.OnPrimary);
        AddWithRgb("link", colors.Link);
        AddWithRgb("link-hover", colors.LinkHover);
        AddWithRgb("page", colors.Page);
        AddWithRgb("surface", colors.Surface);
        AddWithRgb("card", colors.Card);
        AddWithRgb("surface-muted", colors.SurfaceMuted);
        AddWithRgb("secondary-bg", colors.SecondaryBackground);
        AddWithRgb("text", colors.Text);
        Add("heading", colors.Heading);
        AddWithRgb("muted", colors.Muted);
        AddWithRgb("danger", colors.Danger);
        AddWithRgb("success", colors.Success);
        AddWithRgb("warning", colors.Warning);
        AddWithRgb("info", colors.Info);
        Add("code", colors.Code);
        Add("border", colors.Border);
        Add("control-border", colors.ControlBorder);
        Add("navbar-bg", colors.Navbar);
        Add("navbar-strong", colors.NavbarStrong);
        Add("navbar-text", colors.NavbarText);
        Add("navbar-border", colors.NavbarBorder);
        tokens.Add(("page-gradient", colors.PageTintStart is { } tint
            ? $"linear-gradient(135deg, {tint.ToHex()} 0%, {colors.Page.ToHex()} 48%, {tint.ToHex()} 100%)"
            : "none"));

        // The icons are images, which cannot read a custom property, so they are drawn in the color they need.
        tokens.Add(("navbar-toggler-icon", GetIcon(30, colors.NavbarText, 2, "M4 7h22M4 15h22M4 23h22")));
        tokens.Add(("check-icon", GetIcon(20, palette.OnPrimary, 3, "M5 10.5l3.5 3.5L15 7")));
        tokens.Add(("indeterminate-icon", GetIcon(20, palette.OnPrimary, 3, "M6 10h8")));
        tokens.Add(("radio-icon", GetDot(palette.OnPrimary, 2)));
        tokens.Add(("switch-icon", GetDot(palette.OnPrimary, 3)));

        return tokens;

        void Add(string name, ThemeColor color)
            => tokens.Add((name, color.ToHex()));

        void AddWithRgb(string name, ThemeColor color)
        {
            Add(name, color);
            tokens.Add(($"{name}-rgb", color.ToTriplet()));
        }
    }

    private static List<(string Name, string Value)> GetShape(ThemeScheme scheme)
    {
        var fontFamily = ThemeTypography.GetFontStack(scheme.FontFamily) ?? ThemeTypography.GetFontStack(ThemeTypography.SystemFont);
        var tokens = new List<(string, string)>
        {
            ("font-family", fontFamily),
            ("heading-font-family", ThemeTypography.GetFontStack(scheme.HeadingFontFamily) ?? fontFamily),
            ("font-scale", GetScale(scheme.FontScale, ThemeTypography.MinFontScale, ThemeTypography.MaxFontScale)),
            ("radius-scale", GetScale(scheme.RadiusScale, ThemeTypography.MinRadiusScale, ThemeTypography.MaxRadiusScale)),
            ("density", GetScale(scheme.Density, ThemeTypography.MinDensity, ThemeTypography.MaxDensity)),
        };

        // Left out when empty, so the theme's own container widths apply.
        if (scheme.ContentWidth is { } width)
        {
            var clamped = Math.Clamp(width, ThemeTypography.MinContentWidth, ThemeTypography.MaxContentWidth);
            tokens.Add(("content-width", $"{clamped.ToString(CultureInfo.InvariantCulture)}px"));
        }

        return tokens;
    }

    private static string GetScale(double? value, double min, double max)
        => ThemeTypography.Format(value is { } scale && double.IsFinite(scale) ? Math.Clamp(scale, min, max) : 1);

    private static string GetIcon(int size, ThemeColor color, int width, string path)
        => string.Create(CultureInfo.InvariantCulture, $"url(\"data:image/svg+xml,%3csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {size} {size}'%3e%3cpath fill='none' stroke='%23{color.ToHex()[1..]}' stroke-linecap='round' stroke-linejoin='round' stroke-width='{width}' d='{path}'/%3e%3c/svg%3e\")");

    private static string GetDot(ThemeColor color, int radius)
        => string.Create(CultureInfo.InvariantCulture, $"url(\"data:image/svg+xml,%3csvg xmlns='http://www.w3.org/2000/svg' viewBox='-4 -4 8 8'%3e%3ccircle r='{radius}' fill='%23{color.ToHex()[1..]}'/%3e%3c/svg%3e\")");

    private static void AppendRule(StringBuilder css, string selector, IEnumerable<(string Name, string Value)> tokens)
    {
        css.Append(selector).Append('{');

        foreach (var (name, value) in tokens)
        {
            css.Append("--cs-").Append(name).Append(':').Append(value).Append(';');
        }

        css.Append("}\n");
    }

    [GeneratedRegex(@"\A[A-Za-z0-9-]+\z")]
    private static partial Regex IdRegex();
}
