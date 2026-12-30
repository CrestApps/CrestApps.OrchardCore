using System.Text;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.Theming.Core.Schemes;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// Checks the values of a starter design's parameters and writes them for its files. A value is only ever text, a color, an
/// address, a number or the name of something: none can bring Liquid, HTML, CSS or a script.
/// </summary>
internal sealed partial class StarterDesignValues
{
    /// <summary>
    /// The lowest contrast of a text with what is behind it, by WCAG 2 level AA.
    /// </summary>
    public const double MinContrast = 4.5;

    private const int MaxTextLength = 300;

    private const int MaxMultilineLength = 1000;

    private const int MaxAddressLength = 2000;

    private static readonly ThemeColor _ink = ThemeColor.Parse("#111111");

    private readonly Dictionary<string, StarterDesignValue> _values = new(StringComparer.Ordinal);
    private readonly List<IReadOnlyDictionary<string, StarterDesignValue>> _sections = [];
    private readonly List<string> _errors = [];
    private readonly List<string> _notes = [];

    private readonly IStringLocalizer S;

    private StarterDesignValues(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the values as they are used, for the profile to remember.
    /// </summary>
    public ThemeStarterDesignSettings Settings { get; } = new() { Sections = [] };

    /// <summary>
    /// Gets what is wrong with the values.
    /// </summary>
    public IReadOnlyList<string> Errors => _errors;

    /// <summary>
    /// Gets what was corrected.
    /// </summary>
    public IReadOnlyList<string> Notes => _notes;

    /// <summary>
    /// Checks and completes the values for a design.
    /// </summary>
    /// <param name="design">The design.</param>
    /// <param name="given">The values, by the name of the parameter.</param>
    /// <param name="sections">The sections of the home page.</param>
    /// <param name="types">What the content types a section can show are called, by name.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public static StarterDesignValues Create(
        ThemeStarterDesign design,
        IReadOnlyDictionary<string, string> given,
        IReadOnlyList<ThemeStarterDesignSection> sections,
        IReadOnlyDictionary<string, string> types,
        IStringLocalizer stringLocalizer)
    {
        var values = new StarterDesignValues(stringLocalizer);

        values.AddParameters(design, given);
        values.AddSections(design, sections, types);

        return values;
    }

    /// <summary>
    /// Fills in a file of the design.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <param name="isStylesheet">Whether it is a stylesheet.</param>
    public string Render(string source, bool isStylesheet)
        => StarterDesignRenderer.Render(source, _values, _sections, isStylesheet);

    private void AddParameters(ThemeStarterDesign design, IReadOnlyDictionary<string, string> given)
    {
        var unknown = given.Keys.Where(name => !design.Parameters.Exists(parameter => Matches(parameter, name))).ToArray();

        if (unknown.Length > 0)
        {
            _errors.Add(S["The design '{0}' has no parameter named {1}. It has: {2}.", design.DisplayName, string.Join(", ", unknown), string.Join(", ", design.Parameters.Select(parameter => parameter.Name))]);
        }

        // A color is corrected against the ones it is read on, so those come first.
        var colors = new Dictionary<string, ThemeColor>(StringComparer.Ordinal);

        foreach (var parameter in design.Parameters.OrderBy(parameter => parameter.ReadOn?.Count > 0))
        {
            var value = (given.FirstOrDefault(entry => Matches(parameter, entry.Key)).Value ?? parameter.Default ?? string.Empty).Trim();

            if (value.Length == 0 && parameter.Type is ThemeStarterDesignParameterType.Color or ThemeStarterDesignParameterType.Font)
            {
                value = parameter.Default ?? string.Empty;
            }

            Settings.Values[parameter.Name] = parameter.Type == ThemeStarterDesignParameterType.Color
                ? AddColor(parameter, value, colors)
                : Add(parameter, value);
        }
    }

    private string Add(ThemeStarterDesignParameter parameter, string value)
    {
        var name = parameter.Name;
        var label = GetLabel(parameter);

        if (value.Length == 0)
        {
            _values[name] = new(string.Empty, null);

            return value;
        }

        switch (parameter.Type)
        {
            case ThemeStarterDesignParameterType.Text:
            case ThemeStarterDesignParameterType.MultilineText:
                var isMultiline = parameter.Type == ThemeStarterDesignParameterType.MultilineText;

                _values[name] = new(EncodeText(label, value, isMultiline ? MaxMultilineLength : MaxTextLength, isMultiline), null);

                return value;
            case ThemeStarterDesignParameterType.Font:
                var stack = StarterDesignFonts.FindStack(value);

                if (stack is null)
                {
                    _errors.Add(S["'{0}' is no font for {1}. Choose one of these: {2}.", value, label, string.Join(", ", StarterDesignFonts.Descriptions.Keys)]);
                }

                _values[name] = new(value, stack);

                return value;
            case ThemeStarterDesignParameterType.Boolean:
                if (!bool.TryParse(value, out var isTrue))
                {
                    _errors.Add(S["{0} takes true or false, not '{1}'.", label, value]);
                }

                _values[name] = new(isTrue ? "true" : string.Empty, null);

                return isTrue ? "true" : "false";
            case ThemeStarterDesignParameterType.Link:
                // A path of the site starts with ~/, which also works when the site has a prefix of its own.
                value = value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal) ? $"~{value}" : value;

                return AddMatch(name, value, value.Length <= MaxAddressLength && LinkPattern().IsMatch(value), S["{0} takes a path of this site such as ~/menu, or a web, e-mail or phone address, without spaces or quotes. '{1}' is none.", label, value]);
            case ThemeStarterDesignParameterType.Image:
                value = value.TrimStart('~').TrimStart('/');

                return AddMatch(name, value, value.Length <= MaxAddressLength && ImagePattern().IsMatch(value) && !value.Contains("..", StringComparison.Ordinal), S["{0} takes the path of a picture in the media library, such as banners/shop.jpg. '{1}' is none.", label, value]);
            case ThemeStarterDesignParameterType.Email:
                return AddMatch(name, value, value.Length <= MaxTextLength && EmailPattern().IsMatch(value), S["{0} takes an e-mail address. '{1}' is none.", label, value]);
            case ThemeStarterDesignParameterType.Phone:
                AddMatch(name, value, PhonePattern().IsMatch(value), S["{0} takes a phone number of digits, spaces, dots, dashes, parentheses and a plus sign. '{1}' is none.", label, value]);
                _values[$"{name}.digits"] = new(string.Concat(value.Where(character => character == '+' || char.IsAsciiDigit(character))), null);

                return value;
            default:
                throw new InvalidOperationException($"The type of the parameter '{name}' is unknown.");
        }
    }

    private string AddMatch(string name, string value, bool isValid, string error)
    {
        if (!isValid)
        {
            _errors.Add(error);
        }

        // What is left has no quote, brace or angle bracket. An ampersand is one of the address, which Liquid encodes itself.
        _values[name] = new(isValid ? value : "-", null);

        return value;
    }

    private string AddColor(ThemeStarterDesignParameter parameter, string value, Dictionary<string, ThemeColor> colors)
    {
        if (!ColorPattern().IsMatch(value) || !ThemeColor.TryParse(value, out var color))
        {
            _errors.Add(S["{0} takes a color such as #1f5fd6. '{1}' is none.", GetLabel(parameter), value]);
            color = ThemeColor.TryParse(parameter.Default, out var initial) ? initial : ThemeColor.Black;
        }

        // A text is also read on the slightly darker or lighter surface next to each background.
        var backgrounds = (parameter.ReadOn ?? [])
            .Where(colors.ContainsKey)
            .SelectMany(name => new[] { colors[name], GetSurface(colors[name]) })
            .ToArray();

        if (backgrounds.Length > 0 && color.MinContrast(backgrounds) < MinContrast)
        {
            var corrected = EnsureReadable(color, backgrounds, GetTextOn(backgrounds[0]));

            _notes.Add(S["The color {0} can't be read well on {1}: a contrast of {2:0.0}, and it takes {3:0.0}. {4} is used for {5} instead.", color.ToHex(), backgrounds[0].ToHex(), color.MinContrast(backgrounds), MinContrast, corrected.ToHex(), GetLabel(parameter)]);
            color = corrected;
        }

        colors[parameter.Name] = color;

        var textOn = GetTextOn(color);
        var surface = GetSurface(color);
        var mutedTarget = backgrounds.Length > 0 ? backgrounds : [color, surface];
        var faded = backgrounds.Length > 0 ? color.Mix(backgrounds[0], 0.72) : textOn.Mix(color, 0.72);

        Set(string.Empty, color);
        Set(".on", textOn);
        Set(".surface", surface);

        // Text that is less important: this color on what it is read on, or the text on this color.
        Set(".muted", EnsureReadable(faded, mutedTarget, backgrounds.Length > 0 ? color : textOn));

        // Away from the text on it, so a button that is pointed at is read at least as well.
        Set(".hover", color.Mix(textOn.IsLight ? ThemeColor.Black : ThemeColor.White, 0.84));
        _values[$"{parameter.Name}.scheme"] = new(textOn.IsLight ? "dark" : "light", textOn.IsLight ? "dark" : "light");
        _values[$"{parameter.Name}.rgb"] = new(color.ToTriplet(), color.ToTriplet());

        return color.ToHex();

        void Set(string suffix, ThemeColor result)
            => _values[parameter.Name + suffix] = new(result.ToHex(), result.ToHex());
    }

    private void AddSections(ThemeStarterDesign design, IReadOnlyList<ThemeStarterDesignSection> sections, IReadOnlyDictionary<string, string> types)
    {
        if (sections.Count > design.MaxSections)
        {
            _errors.Add(S["The home page of this design has room for {0} sections.", design.MaxSections]);

            return;
        }

        foreach (var section in sections)
        {
            var type = section.ContentType?.Trim();
            var name = types.Keys.FirstOrDefault(name => string.Equals(name, type, StringComparison.OrdinalIgnoreCase));

            if (name is null)
            {
                _errors.Add(types.Count == 0
                    ? S["There is no content type '{0}' a section can show. The site has none yet.", type]
                    : S["There is no content type '{0}' a section can show. These are: {1}.", type, string.Join(", ", types.Keys)]);

                continue;
            }

            if (section.Count is < 1 or > ThemeStarterDesignSection.MaxCount)
            {
                _errors.Add(S["A section shows 1 to {0} items, not {1}.", ThemeStarterDesignSection.MaxCount, section.Count]);
            }

            var order = section.Show ?? ThemeStarterDesignSectionOrder.Newest;

            Settings.Sections.Add(new()
            {
                ContentType = name,
                Heading = section.Heading?.Trim(),
                Text = section.Text?.Trim(),
                Show = order,
                Count = section.Count,
            });
            _sections.Add(new Dictionary<string, StarterDesignValue>(StringComparer.Ordinal)
            {
                ["section.number"] = new((_sections.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), null),
                ["section.type"] = new(name, null),
                ["section.typeName"] = new(EncodeText(name, types[name], MaxTextLength, isMultiline: false), null),
                ["section.heading"] = new(EncodeText("heading", section.Heading?.Trim() ?? string.Empty, MaxTextLength, isMultiline: false), null),
                ["section.text"] = new(EncodeText("text", section.Text?.Trim() ?? string.Empty, MaxTextLength, isMultiline: false), null),
                ["section.show"] = new(order.ToString(), null),
                ["section.count"] = new(section.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), null),
            });
        }
    }

    private string EncodeText(string name, string value, int maxLength, bool isMultiline)
    {
        if (value.Length > maxLength)
        {
            _errors.Add(S["{0} can have up to {1} characters, and has {2}.", name, maxLength, value.Length]);
        }

        var encoded = new StringBuilder(value.Length + 16);

        foreach (var character in value.ReplaceLineEndings("\n"))
        {
            // Braces and brackets would begin a tag of Liquid or of the design's own files.
            encoded.Append(character switch
            {
                '\n' => isMultiline ? "<br>" : " ",
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\'' => "&#39;",
                '{' => "&#123;",
                '}' => "&#125;",
                '[' => "&#91;",
                ']' => "&#93;",
                '\\' => "&#92;",
                _ when char.IsControl(character) => string.Empty,
                _ => character.ToString(),
            });
        }

        return encoded.ToString();
    }

    private static ThemeColor GetTextOn(ThemeColor background)
    {
        // Pure black only where nothing softer can be read.
        var dark = background.ContrastWith(_ink) >= MinContrast ? _ink : ThemeColor.Black;

        return background.ContrastWith(ThemeColor.White) >= background.ContrastWith(dark) ? ThemeColor.White : dark;
    }

    // Towards the text, as shades usually go, or away from it on a color in between, where the text could no longer be read.
    private static ThemeColor GetSurface(ThemeColor background)
    {
        var text = GetTextOn(background);
        var surface = Round(background.Mix(text, 0.95));

        return surface.ContrastWith(text) >= MinContrast
            ? surface
            : Round(background.Mix(text.IsLight ? ThemeColor.Black : ThemeColor.White, 0.95));
    }

    // Measured on the color that is written: rounding it to a hexadecimal one can take it just below what can be read.
    private static ThemeColor EnsureReadable(ThemeColor color, IReadOnlyCollection<ThemeColor> backgrounds, ThemeColor target)
    {
        var minimum = MinContrast;
        ThemeColor result;

        do
        {
            result = Round(color.EnsureContrast(backgrounds, minimum, target));
            minimum += 0.02;
        }
        while (result.MinContrast(backgrounds) < MinContrast && minimum < MinContrast + 0.4);

        return result;
    }

    private static ThemeColor Round(ThemeColor color)
        => ThemeColor.Parse(color.ToHex());

    // A person sees the label of a field, and the AI its name.
    private static string GetLabel(ThemeStarterDesignParameter parameter)
        => string.IsNullOrEmpty(parameter.Label) || parameter.Label == parameter.Name ? parameter.Name : $"{parameter.Label} ({parameter.Name})";

    private static bool Matches(ThemeStarterDesignParameter parameter, string name)
        => string.Equals(parameter.Name, name, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex("^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$", RegexOptions.CultureInvariant)]
    private static partial Regex ColorPattern();

    [GeneratedRegex(@"^(?:~?/(?![/\\])|#|https?://[\p{L}\p{N}]|mailto:|tel:)[\p{L}\p{N}\-._~:/?#@!$&*+,;=%]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"^[\p{L}\p{N}_-][\p{L}\p{N}_\-./ ]*\.(?:jpe?g|png|webp|avif|gif)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImagePattern();

    [GeneratedRegex(@"^[A-Za-z0-9._+-]{1,64}@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"^\+?[0-9 ().-]{3,30}$", RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();
}
