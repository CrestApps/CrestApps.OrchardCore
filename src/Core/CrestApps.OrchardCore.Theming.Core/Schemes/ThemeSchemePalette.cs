using CrestApps.OrchardCore.Theming.Models;

namespace CrestApps.OrchardCore.Theming.Core.Schemes;

/// <summary>
/// The colors of a <see cref="ThemeScheme"/>, light and dark. What its optional settings leave empty is worked out from
/// its four colors, and text and the borders of controls are raised to the contrast of WCAG 2.2 AA against every surface
/// they sit on, whatever colors an administrator picks.
/// </summary>
/// <remarks>Derived from Orchard Core's TheAdmin theme, see THIRD-PARTY-NOTICES.md.</remarks>
public sealed class ThemeSchemePalette
{
    /// <summary>
    /// The contrast text is raised to: the 4.5 of WCAG 2.2 AA, with a small margin for rounding.
    /// </summary>
    public const double TextContrast = 4.6;

    /// <summary>
    /// The contrast the borders of controls are raised to: the 3 of WCAG 2.2 AA, with a small margin for rounding.
    /// </summary>
    public const double UiContrast = 3.1;

    private static readonly ThemeColor _text = ThemeColor.Parse("#212529");
    private static readonly ThemeColor _muted = ThemeColor.Parse("#6d7384");
    private static readonly ThemeColor _lightNavbar = ThemeColor.Parse("#f1f3f5");
    private static readonly ThemeColor _lightNavbarText = ThemeColor.Parse("#495057");

    // Bootstrap's own colors, which only read on white.
    private static readonly ThemeColor _danger = ThemeColor.Parse("#dc3545");
    private static readonly ThemeColor _success = ThemeColor.Parse("#198754");
    private static readonly ThemeColor _warning = ThemeColor.Parse("#ffc107");
    private static readonly ThemeColor _info = ThemeColor.Parse("#0dcaf0");
    private static readonly ThemeColor _code = ThemeColor.Parse("#d63384");

    private readonly ThemeColor _primary;
    private readonly ThemeColor _deep;
    private readonly ThemeColor _ink;
    private readonly ThemeColor _accent;
    private readonly ThemeColor? _page;
    private readonly ThemeColor? _tint;
    private readonly ThemeColor? _tintDark;
    private readonly double _hue;
    private readonly double _saturation;
    private readonly bool _hasLightNavbar;

    private ThemeSchemePalette(
        ThemeScheme scheme,
        ThemeColor primary,
        ThemeColor deep,
        ThemeColor ink,
        ThemeColor accent,
        ThemeColor? onPrimary,
        ThemeColor? page,
        ThemeColor? tint,
        ThemeColor? tintDark)
    {
        var (hue, saturation) = deep.ToHueSaturation();

        _primary = primary;
        _deep = deep;
        _ink = ink;
        _accent = accent;
        _page = page;
        _tint = tint;
        _tintDark = tintDark;
        _hasLightNavbar = scheme.LightNavbar;
        _hue = scheme.Hue is { } pickedHue && double.IsFinite(pickedHue) ? ((pickedHue % 360) + 360) % 360 : hue;

        // The saturation of the deep color is stretched, so a muted deep color still tints the surfaces visibly.
        _saturation = scheme.Saturation is { } pickedSaturation && double.IsFinite(pickedSaturation)
            ? Math.Clamp(pickedSaturation, 0, 1)
            : Math.Clamp(saturation / 0.7, 0.08, 1);
        OnPrimary = onPrimary ?? GetTextOn(primary);

        // The ink may itself be too light to darken toward, so black finishes the job.
        var readable = OnPrimary.IsLight
            ? primary.EnsureContrast([OnPrimary], TextContrast, ink).EnsureContrast([OnPrimary], TextContrast, ThemeColor.Black)
            : primary.EnsureContrast([OnPrimary], TextContrast, ThemeColor.White);

        Light = CreateLight(readable);
        Dark = CreateDark(readable);
        Swatch = _hasLightNavbar ? [_lightNavbar, primary, deep, accent] : [deep, primary, accent, ink];
    }

    /// <summary>
    /// Gets the color of text on the primary color.
    /// </summary>
    public ThemeColor OnPrimary { get; }

    /// <summary>
    /// Gets the colors of the light mode.
    /// </summary>
    public ThemeSchemeColors Light { get; }

    /// <summary>
    /// Gets the colors of the dark mode.
    /// </summary>
    public ThemeSchemeColors Dark { get; }

    /// <summary>
    /// Gets the colors that stand for the scheme in pickers and lists, the navigation bar's first.
    /// </summary>
    public IReadOnlyList<ThemeColor> Swatch { get; }

    /// <summary>
    /// Works out the colors of a scheme.
    /// </summary>
    /// <param name="scheme">The scheme.</param>
    /// <returns>The colors, or <see langword="null"/> when one of the scheme's colors is not valid.</returns>
    public static ThemeSchemePalette Create(ThemeScheme scheme)
    {
        ArgumentNullException.ThrowIfNull(scheme);

        if (!ThemeColor.TryParse(scheme.Primary, out var primary) ||
            !ThemeColor.TryParse(scheme.Deep, out var deep) ||
            !ThemeColor.TryParse(scheme.Ink, out var ink) ||
            !ThemeColor.TryParse(scheme.Accent, out var accent) ||
            !TryParseOptional(scheme.OnPrimary, out var onPrimary) ||
            !TryParseOptional(scheme.Page, out var page) ||
            !TryParseOptional(scheme.Tint, out var tint) ||
            !TryParseOptional(scheme.TintDark, out var tintDark))
        {
            return null;
        }

        return new ThemeSchemePalette(scheme, primary, deep, ink, accent, onPrimary, page, tint, tintDark);
    }

    /// <summary>
    /// The color of text on a background: white, unless white would only read on a much darker background.
    /// </summary>
    private ThemeColor GetTextOn(ThemeColor background)
    {
        if (background.ContrastWith(ThemeColor.White) >= 3)
        {
            return ThemeColor.White;
        }

        return _ink.ContrastWith(background) >= TextContrast ? _ink : new ThemeColor(17, 17, 17);
    }

    // Hovering and pressing move the primary color away from its text. The color it moves toward may itself be light, so
    // black finishes the job.
    private ThemeColor Press(ThemeColor primary, ThemeColor towardDark, double amount)
        => OnPrimary.IsLight
            ? towardDark.Mix(primary, amount).EnsureContrast([OnPrimary], TextContrast, ThemeColor.Black)
            : ThemeColor.White.Mix(primary, amount).EnsureContrast([OnPrimary], TextContrast, ThemeColor.White);

    private ThemeSchemeColors CreateLight(ThemeColor primary)
    {
        var k = _saturation;
        var page = _page ?? ThemeColor.FromHsl(_hue, 0.5 * k, 0.97);
        var surfaceMuted = ThemeColor.FromHsl(_hue, 0.6 * k, 0.976);
        var secondary = ThemeColor.FromHsl(_hue, 0.5 * k, 0.93);
        ThemeColor? tint = _tint is { } picked ? picked.Mix(page, 0.1) : null;

        // A card stands out from the page: white on a tinted page, and a faint gray on a white one.
        var card = page.Luminance > 0.97 ? surfaceMuted : ThemeColor.White;
        ThemeColor[] surfaces = [page, ThemeColor.White, surfaceMuted, tint ?? page];

        // Text also sits on secondary backgrounds and on the rows of striped tables and tables that react to the pointer.
        ThemeColor[] textSurfaces = [.. surfaces, secondary, ThemeColor.Black.Mix(card, 0.075), ThemeColor.Black.Mix(ThemeColor.White, 0.075)];
        var border = ThemeColor.FromHsl(_hue, 0.38 * k, 0.88);
        // White text needs a bar that is dark enough for it.
        var navbar = _hasLightNavbar ? _lightNavbar : _deep;
        var navbarStrong = _hasLightNavbar ? _text : GetTextOn(navbar);
        var primarySubtle = primary.Mix(ThemeColor.White, 0.2);

        // What is selected has the subtle primary color behind its text and its description.
        ThemeColor[] quietTextSurfaces = [.. textSurfaces, primarySubtle];

        if (navbarStrong.IsLight)
        {
            navbar = navbar.EnsureContrast([navbarStrong], TextContrast, ThemeColor.Black);
        }

        return new ThemeSchemeColors
        {
            Primary = primary,
            PrimaryHover = Press(primary, _deep, 0.22),
            PrimaryActive = Press(primary, _deep, 0.34),
            PrimarySubtle = primarySubtle,
            PrimaryBorderSubtle = primary.Mix(ThemeColor.White, 0.4),
            PrimaryEmphasis = primary.Mix(ThemeColor.Black, 0.4).EnsureContrast(quietTextSurfaces, TextContrast, ThemeColor.Black),
            Link = primary.EnsureContrast(textSurfaces, TextContrast, _ink).EnsureContrast(textSurfaces, TextContrast, ThemeColor.Black),
            LinkHover = _deep.EnsureContrast(textSurfaces, TextContrast, ThemeColor.Black),
            Page = page,
            PageTintStart = tint,
            Surface = ThemeColor.White,
            Card = card,
            SurfaceMuted = surfaceMuted,
            SecondaryBackground = secondary,
            Text = _text.EnsureContrast(quietTextSurfaces, TextContrast, ThemeColor.Black),
            Heading = _deep.EnsureContrast(textSurfaces, TextContrast, ThemeColor.Black),
            Muted = _muted.EnsureContrast(quietTextSurfaces, TextContrast, ThemeColor.Black),
            Danger = _danger.EnsureContrast(textSurfaces, TextContrast, ThemeColor.Black),
            Success = _success.EnsureContrast(textSurfaces, TextContrast, ThemeColor.Black),
            Warning = _warning.EnsureContrast(textSurfaces, TextContrast, ThemeColor.Black),
            Info = _info.EnsureContrast(textSurfaces, TextContrast, ThemeColor.Black),
            Code = _code.EnsureContrast(textSurfaces, TextContrast, ThemeColor.Black),
            Border = border,
            ControlBorder = border.EnsureContrast(surfaces, UiContrast, _text),
            Navbar = navbar,
            NavbarStrong = navbarStrong,
            NavbarText = _hasLightNavbar ? _lightNavbarText : GetNavbarText(navbar),
            NavbarBorder = _hasLightNavbar ? border : navbar,
            Surfaces = surfaces,
        };
    }

    private ThemeSchemeColors CreateDark(ThemeColor primary)
    {
        var k = _saturation;
        var page = ThemeColor.FromHsl(_hue, 0.57 * k, 0.135);
        var surface = ThemeColor.FromHsl(_hue, 0.57 * k, 0.185);
        var surfaceMuted = ThemeColor.FromHsl(_hue, 0.56 * k, 0.17);
        var secondary = ThemeColor.FromHsl(_hue, 0.55 * k, 0.233);
        ThemeColor? tint = _tintDark is { } picked ? picked.Mix(page, 0.12) : null;
        ThemeColor[] surfaces = [page, surface, surfaceMuted, tint ?? page];
        ThemeColor[] textSurfaces = [.. surfaces, secondary, ThemeColor.White.Mix(surface, 0.075)];
        var border = ThemeColor.FromHsl(_hue, 0.49 * k, 0.3);
        var navbar = ThemeColor.FromHsl(_hue, 0.6 * k, 0.1);
        var link = _accent.EnsureContrast(textSurfaces, TextContrast, ThemeColor.White);
        var subtleBase = ThemeColor.FromHsl(_hue, 0.57 * k, 0.12);
        var primarySubtle = primary.Mix(subtleBase, 0.22);
        ThemeColor[] quietTextSurfaces = [.. textSurfaces, primarySubtle];

        return new ThemeSchemeColors
        {
            Primary = primary,
            PrimaryHover = Press(primary, _ink, 0.14),
            PrimaryActive = Press(primary, _ink, 0.24),
            PrimarySubtle = primarySubtle,
            PrimaryBorderSubtle = primary.Mix(subtleBase, 0.5),
            PrimaryEmphasis = _accent.Mix(ThemeColor.White, 0.6).EnsureContrast(quietTextSurfaces, TextContrast, ThemeColor.White),
            Link = link,
            LinkHover = link.Mix(ThemeColor.White, 0.7),
            Page = page,
            PageTintStart = tint,
            Surface = surface,
            Card = surface,
            SurfaceMuted = surfaceMuted,
            SecondaryBackground = secondary,
            Text = ThemeColor.FromHsl(_hue, 0.2 * k, 0.88),
            Heading = ThemeColor.FromHsl(_hue, 0.3 * k, 0.94),
            Muted = ThemeColor.FromHsl(_hue, 0.2 * k, 0.70).EnsureContrast(quietTextSurfaces, TextContrast, ThemeColor.White),
            Danger = _danger.EnsureContrast(textSurfaces, TextContrast, ThemeColor.White),
            Success = _success.EnsureContrast(textSurfaces, TextContrast, ThemeColor.White),
            Warning = _warning.EnsureContrast(textSurfaces, TextContrast, ThemeColor.White),
            Info = _info.EnsureContrast(textSurfaces, TextContrast, ThemeColor.White),
            Code = _code.EnsureContrast(textSurfaces, TextContrast, ThemeColor.White),
            Border = border,
            ControlBorder = border.EnsureContrast(surfaces, UiContrast, ThemeColor.White),
            Navbar = navbar,
            NavbarStrong = ThemeColor.White,
            NavbarText = GetNavbarText(navbar),
            NavbarBorder = border,
            Surfaces = surfaces,
        };
    }

    // The links of the navigation bar are quieter than the brand, and still read.
    private ThemeColor GetNavbarText(ThemeColor navbar)
    {
        var strong = GetTextOn(navbar);

        return strong.Mix(navbar, 0.72).EnsureContrast([navbar], TextContrast, strong.IsLight ? ThemeColor.White : ThemeColor.Black);
    }

    private static bool TryParseOptional(string value, out ThemeColor? color)
    {
        color = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!ThemeColor.TryParse(value, out var parsed))
        {
            return false;
        }

        color = parsed;

        return true;
    }
}
