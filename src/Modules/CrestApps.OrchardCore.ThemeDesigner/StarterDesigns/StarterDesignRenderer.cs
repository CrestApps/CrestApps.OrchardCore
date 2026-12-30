using System.Text;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// Fills in the files of a starter design. What it writes is an ordinary template or stylesheet, which a person or the AI
/// can go on changing.
/// </summary>
internal static partial class StarterDesignRenderer
{
    /// <summary>
    /// The name of the part that is repeated for each section of the home page.
    /// </summary>
    public const string SectionsName = "sections";

    /// <summary>
    /// Fills in one file.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <param name="values">The values, by name.</param>
    /// <param name="sections">The values of each section, by name.</param>
    /// <param name="isStylesheet">Whether the file is a stylesheet.</param>
    /// <exception cref="InvalidOperationException">The file asks for something the design doesn't have.</exception>
    public static string Render(
        string source,
        IReadOnlyDictionary<string, StarterDesignValue> values,
        IReadOnlyList<IReadOnlyDictionary<string, StarterDesignValue>> sections,
        bool isStylesheet)
    {
        var output = new StringBuilder(source.Length);
        var tokens = TokenPattern().Matches(source);
        var end = Render(source, tokens, 0, 0, null, values, null, sections, isStylesheet, output);

        return end == source.Length ? output.ToString() : throw new InvalidOperationException("A part of the design is closed and was never opened.");
    }

    // Returns where it stopped reading: after the tag that closes the part, or at the end of the file.
    private static int Render(
        string source,
        MatchCollection tokens,
        int token,
        int position,
        string part,
        IReadOnlyDictionary<string, StarterDesignValue> values,
        IReadOnlyDictionary<string, StarterDesignValue> section,
        IReadOnlyList<IReadOnlyDictionary<string, StarterDesignValue>> sections,
        bool isStylesheet,
        StringBuilder output)
    {
        while (token < tokens.Count)
        {
            var match = tokens[token];

            if (match.Index < position)
            {
                token++;

                continue;
            }

            output?.Append(source, position, match.Index - position);
            position = match.Index + match.Length;
            token++;

            var name = match.Groups["name"].Value;

            switch (match.Groups["kind"].Value)
            {
                case "/":
                    return name == part ? position : throw new InvalidOperationException($"'{name}' is closed where '{part}' should be.");
                case "" when output is null:
                    break;
                case "":
                    var value = Find(name, values, section);
                    output.Append((isStylesheet ? value.Css : value.Markup) ?? throw new InvalidOperationException($"'{name}' can't be written in this kind of file."));

                    break;
                case var _ when name == SectionsName && match.Groups["kind"].Value == "#":
                    var end = Render(source, tokens, token, position, name, values, section, sections, isStylesheet, null);

                    foreach (var item in output is null ? [] : sections)
                    {
                        Render(source, tokens, token, position, name, values, item, sections, isStylesheet, output);
                    }

                    position = end;

                    break;
                case var kind:
                    // What is left out may be about a section, which there is none of here.
                    var isShown = output is not null && (name == SectionsName ? sections.Count == 0 : Find(name, values, section).IsEmpty) == (kind == "^");

                    position = Render(source, tokens, token, position, name, values, section, sections, isStylesheet, isShown ? output : null);

                    break;
            }
        }

        if (part is not null)
        {
            throw new InvalidOperationException($"'{part}' is never closed.");
        }

        output?.Append(source, position, source.Length - position);

        return source.Length;
    }

    private static StarterDesignValue Find(
        string name,
        IReadOnlyDictionary<string, StarterDesignValue> values,
        IReadOnlyDictionary<string, StarterDesignValue> section)
        => section is not null && section.TryGetValue(name, out var value) || values.TryGetValue(name, out value)
            ? value
            : throw new InvalidOperationException($"The design has no value named '{name}'.");

    [GeneratedRegex(@"\[\[(?<kind>[#^/]?)(?<name>[A-Za-z][A-Za-z0-9]*(?:\.[A-Za-z]+)?)\]\]", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();
}
