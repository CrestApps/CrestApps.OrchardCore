using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore.Theming.Core.Schemes;

/// <summary>
/// The typography, shape and width a scheme can set: how a font is written as a CSS font stack, and the range and the
/// steps of each scale. The editor, the validation and the stylesheet all read them here.
/// </summary>
/// <remarks>Derived from Orchard Core's TheAdmin theme, see THIRD-PARTY-NOTICES.md.</remarks>
public static class ThemeTypography
{
    /// <summary>
    /// The value that names the font of the visitor's operating system.
    /// </summary>
    public const string SystemFont = "system";

    /// <summary>
    /// The longest font a scheme may name, with every family of its list.
    /// </summary>
    public const int MaxFontFamilyLength = 200;

    /// <summary>
    /// The smallest scale of the text.
    /// </summary>
    public const double MinFontScale = 0.875;

    /// <summary>
    /// The largest scale of the text.
    /// </summary>
    public const double MaxFontScale = 1.125;

    /// <summary>
    /// The smallest scale of the corner radii.
    /// </summary>
    public const double MinRadiusScale = 0;

    /// <summary>
    /// The largest scale of the corner radii.
    /// </summary>
    public const double MaxRadiusScale = 1.5;

    /// <summary>
    /// The smallest scale of the spacing.
    /// </summary>
    public const double MinDensity = 0.75;

    /// <summary>
    /// The largest scale of the spacing.
    /// </summary>
    public const double MaxDensity = 1.25;

    /// <summary>
    /// The narrowest content width, in pixels.
    /// </summary>
    public const int MinContentWidth = 960;

    /// <summary>
    /// The widest content width, in pixels.
    /// </summary>
    public const int MaxContentWidth = 2560;

    private const string SystemStack = "system-ui, -apple-system, \"Segoe UI\", Roboto, \"Helvetica Neue\", \"Noto Sans\", \"Liberation Sans\", Arial, sans-serif, \"Apple Color Emoji\", \"Segoe UI Emoji\", \"Segoe UI Symbol\", \"Noto Color Emoji\"";

    private const string FallbackStack = "system-ui, -apple-system, \"Segoe UI\", Roboto, \"Helvetica Neue\", Arial, sans-serif";

    // The generic families and system keywords of CSS, which are written without quotes.
    private static readonly HashSet<string> _genericFamilies = new(StringComparer.OrdinalIgnoreCase)
    {
        "serif", "sans-serif", "monospace", "cursive", "fantasy", "system-ui", "ui-serif", "ui-sans-serif", "ui-monospace",
        "ui-rounded", "emoji", "math", "fangsong", "-apple-system", "BlinkMacSystemFont",
    };

    /// <summary>
    /// Gets the fonts the editor suggests: ones most devices have.
    /// </summary>
    public static IReadOnlyList<string> SuggestedFonts { get; } =
    [
        "Arial",
        "Georgia, serif",
        "Tahoma",
        "Times New Roman, serif",
        "Trebuchet MS",
        "Verdana",
    ];

    /// <summary>
    /// Gets the scales of the text the editor offers.
    /// </summary>
    public static IReadOnlyList<double> FontScales { get; } = [0.875, 0.9375, 1, 1.0625, 1.125];

    /// <summary>
    /// Gets the scales of the corner radii the editor offers.
    /// </summary>
    public static IReadOnlyList<double> RadiusScales { get; } = [0, 0.5, 1, 1.5];

    /// <summary>
    /// Gets the scales of the spacing the editor offers.
    /// </summary>
    public static IReadOnlyList<double> Densities { get; } = [0.75, 1, 1.25];

    /// <summary>
    /// Gets the content widths the editor offers, in pixels.
    /// </summary>
    public static IReadOnlyList<int> ContentWidths { get; } = [1140, 1440, 1680];

    /// <summary>
    /// Writes a font as a CSS font stack.
    /// </summary>
    /// <param name="value">The font a scheme names.</param>
    /// <returns>
    /// The font stack, which falls back to the visitor's system font, or <see langword="null"/> when the value is empty or
    /// is not a list of font family names.
    /// </returns>
    public static string GetFontStack(string value)
    {
        if (string.Equals(value?.Trim(), SystemFont, StringComparison.OrdinalIgnoreCase))
        {
            return SystemStack;
        }

        if (!TryParseFamilies(value, out var families))
        {
            return null;
        }

        var stack = new StringBuilder();

        foreach (var family in families)
        {
            if (stack.Length > 0)
            {
                stack.Append(", ");
            }

            if (_genericFamilies.Contains(family))
            {
                stack.Append(family);
            }
            else
            {
                stack.Append('"').Append(family).Append('"');
            }
        }

        if (!_genericFamilies.Contains(families[^1]))
        {
            stack.Append(", ").Append(FallbackStack);
        }

        return stack.ToString();
    }

    /// <summary>
    /// Whether a value is empty or a list of font family names separated by commas. A name may be quoted, and holds only
    /// letters, digits, spaces, dashes, underscores and dots, so it can never break out of the stylesheet.
    /// </summary>
    /// <param name="value">The font a scheme names.</param>
    /// <returns><see langword="true"/> when the font can be used.</returns>
    public static bool IsValidFontFamily(string value)
        => string.IsNullOrWhiteSpace(value) || TryParseFamilies(value, out _);

    /// <summary>
    /// Writes a number the way CSS does, whatever the culture.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The number, with no trailing zeros.</returns>
    public static string Format(double value)
        => value.ToString("0.####", CultureInfo.InvariantCulture);

    private static bool TryParseFamilies(string value, out List<string> families)
    {
        families = null;

        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxFontFamilyLength)
        {
            return false;
        }

        var parsed = new List<string>();

        foreach (var part in value.Split(','))
        {
            var family = part.Trim();

            if (family.Length >= 2 && (family[0] is '"' or '\'') && family[^1] == family[0])
            {
                family = family[1..^1].Trim();
            }

            if (family.Length == 0 || family.Any(c => !char.IsLetterOrDigit(c) && c is not (' ' or '-' or '_' or '.')))
            {
                return false;
            }

            parsed.Add(family);
        }

        families = parsed;

        return true;
    }
}
