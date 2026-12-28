using System.Globalization;

namespace CrestApps.OrchardCore.Theming.Core.Schemes;

/// <summary>
/// An sRGB color with unrounded channels (0 to 255), and the color functions the colors of a scheme are worked out with:
/// mixing, hue and saturation, and the contrast of WCAG 2.
/// </summary>
/// <remarks>Derived from Orchard Core's TheAdmin theme, see THIRD-PARTY-NOTICES.md.</remarks>
/// <param name="R">The red channel.</param>
/// <param name="G">The green channel.</param>
/// <param name="B">The blue channel.</param>
public readonly record struct ThemeColor(double R, double G, double B)
{
    /// <summary>
    /// White.
    /// </summary>
    public static readonly ThemeColor White = new(255, 255, 255);

    /// <summary>
    /// Black.
    /// </summary>
    public static readonly ThemeColor Black = new(0, 0, 0);

    /// <summary>
    /// Parses a '#rgb' or '#rrggbb' color.
    /// </summary>
    public static bool TryParse(string value, out ThemeColor color)
    {
        color = default;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var hex = value.Trim().TrimStart('#');

        if (hex.Length == 3)
        {
            hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]);
        }

        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
        {
            return false;
        }

        color = new ThemeColor((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

        return true;
    }

    /// <summary>
    /// Reads a '#rgb' or '#rrggbb' color.
    /// </summary>
    /// <param name="value">The color.</param>
    /// <returns>The color.</returns>
    /// <exception cref="FormatException">The value is not such a color.</exception>
    public static ThemeColor Parse(string value)
        => TryParse(value, out var color) ? color : throw new FormatException($"'{value}' is not a '#rrggbb' color.");

    /// <summary>
    /// The color as '#rrggbb', channels rounded.
    /// </summary>
    public string ToHex()
        => string.Create(CultureInfo.InvariantCulture, $"#{Channel(R):x2}{Channel(G):x2}{Channel(B):x2}");

    /// <summary>
    /// The rounded channels as 'r, g, b', for '-rgb' custom properties.
    /// </summary>
    public string ToTriplet()
        => string.Create(CultureInfo.InvariantCulture, $"{Channel(R)}, {Channel(G)}, {Channel(B)}");

    /// <summary>
    /// The color with an alpha, as 'rgba(r, g, b, a)'.
    /// </summary>
    public string ToRgba(double alpha)
        => string.Create(CultureInfo.InvariantCulture, $"rgba({Channel(R)}, {Channel(G)}, {Channel(B)}, {alpha})");

    /// <inheritdoc/>
    public override string ToString()
        => ToHex();

    /// <summary>
    /// Mixes two colors: this color at <paramref name="weight"/> (0 to 1), the other at the rest.
    /// </summary>
    public ThemeColor Mix(ThemeColor other, double weight)
        => new(
            (R * weight) + (other.R * (1 - weight)),
            (G * weight) + (other.G * (1 - weight)),
            (B * weight) + (other.B * (1 - weight)));

    /// <summary>
    /// A color from its hue (0 to 360), saturation and lightness (0 to 1).
    /// </summary>
    public static ThemeColor FromHsl(double hue, double saturation, double lightness)
    {
        saturation = Math.Clamp(saturation, 0, 1);
        lightness = Math.Clamp(lightness, 0, 1);
        hue = ((hue % 360) + 360) % 360;

        var chroma = (1 - Math.Abs((2 * lightness) - 1)) * saturation;
        var x = chroma * (1 - Math.Abs(((hue / 60) % 2) - 1));
        var m = lightness - (chroma / 2);

        var (r, g, b) = hue switch
        {
            < 60 => (chroma, x, 0d),
            < 120 => (x, chroma, 0d),
            < 180 => (0d, chroma, x),
            < 240 => (0d, x, chroma),
            < 300 => (x, 0d, chroma),
            _ => (chroma, 0d, x),
        };

        return new ThemeColor((r + m) * 255, (g + m) * 255, (b + m) * 255);
    }

    /// <summary>
    /// The hue (0 to 360) and saturation (0 to 1) of the color, in HSL.
    /// </summary>
    public (double Hue, double Saturation) ToHueSaturation()
    {
        var r = R / 255;
        var g = G / 255;
        var b = B / 255;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        var lightness = (max + min) / 2;

        if (delta == 0)
        {
            return (0, 0);
        }

        var saturation = delta / (1 - Math.Abs((2 * lightness) - 1));
        double hue;

        if (max == r)
        {
            hue = 60 * (((g - b) / delta) % 6);
        }
        else if (max == g)
        {
            hue = 60 * (((b - r) / delta) + 2);
        }
        else
        {
            hue = 60 * (((r - g) / delta) + 4);
        }

        return ((hue + 360) % 360, saturation);
    }

    /// <summary>
    /// The relative luminance of WCAG 2.
    /// </summary>
    public double Luminance
        => (0.2126 * ChannelLuminance(R)) + (0.7152 * ChannelLuminance(G)) + (0.0722 * ChannelLuminance(B));

    /// <summary>
    /// Whether the color stands out more from black than from white, so it reads on a dark background.
    /// </summary>
    public bool IsLight
        => ContrastWith(Black) >= ContrastWith(White);

    /// <summary>
    /// The contrast ratio of WCAG 2 between two colors.
    /// </summary>
    public double ContrastWith(ThemeColor other)
    {
        var a = Luminance;
        var b = other.Luminance;

        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>
    /// The lowest contrast of this color against every background.
    /// </summary>
    public double MinContrast(IEnumerable<ThemeColor> backgrounds)
    {
        var lowest = 21d;

        foreach (var background in backgrounds)
        {
            lowest = Math.Min(lowest, ContrastWith(background));
        }

        return lowest;
    }

    /// <summary>
    /// Mixes this color with <paramref name="target"/>, 2% at a time, until it reaches
    /// <paramref name="minimum"/> against every background.
    /// </summary>
    public ThemeColor EnsureContrast(IReadOnlyCollection<ThemeColor> backgrounds, double minimum, ThemeColor target)
    {
        var result = this;

        for (var step = 1; result.MinContrast(backgrounds) < minimum && step <= 50; step++)
        {
            result = target.Mix(this, step * 0.02);
        }

        return result;
    }

    private static double ChannelLuminance(double value)
    {
        var v = value / 255;

        return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    private static int Channel(double value)
        => (int)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);
}
