using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Reads the markup of a previewed page, in which comments number the template that drew each part: it cuts it into parts a
/// model can read, and finds the templates that drew a text.
/// </summary>
internal static partial class ThemePageMarkup
{
    // The markup shown on each side of what was looked for.
    private const int ContextLength = 200;

    /// <summary>
    /// Cuts text into parts that follow each other without a gap, each before a character that starts something new.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="length">The most characters in a part.</param>
    /// <param name="start">The character a part starts with, such as the one that opens a tag.</param>
    public static IReadOnlyList<string> Split(string text, int length, char start)
    {
        text ??= string.Empty;

        var parts = new List<string>();
        var position = 0;

        while (text.Length - position > length)
        {
            var cut = text.LastIndexOf(start, position + length, length);

            if (cut <= position)
            {
                cut = position + length;
            }

            parts.Add(text[position..cut]);
            position = cut;
        }

        parts.Add(text[position..]);

        return parts;
    }

    /// <summary>
    /// Gets the numbers of the templates whose output goes on after <paramref name="markup"/>, the outer one first.
    /// </summary>
    /// <param name="markup">The markup from the start of the page.</param>
    public static IReadOnlyList<int> GetOpen(string markup)
    {
        var open = new List<int>();

        foreach (Match match in MarkPattern().Matches(markup))
        {
            Follow(open, match);
        }

        return open;
    }

    /// <summary>
    /// Gets the numbers of the templates that start in <paramref name="markup"/>.
    /// </summary>
    /// <param name="markup">The markup.</param>
    public static IReadOnlySet<int> GetStarted(string markup)
        => MarkPattern().Matches(markup)
            .Where(match => !match.Groups["end"].Success)
            .Select(match => int.Parse(match.Groups["id"].ValueSpan))
            .ToHashSet();

    /// <summary>
    /// Finds the parts of the page with a text, in the markup itself or else in what a visitor reads.
    /// </summary>
    /// <param name="markup">The page's markup.</param>
    /// <param name="text">The text, such as a heading or a class name.</param>
    /// <returns>One match for each set of templates that drew the text, the first one on the page first.</returns>
    public static IReadOnlyList<ThemePageMatch> Find(string markup, string text)
    {
        text = WhiteSpacePattern().Replace(text ?? string.Empty, " ").Trim();

        if (text.Length == 0)
        {
            return [];
        }

        var plain = Remove(markup, MarkPattern());
        var matches = Find(markup, plain, text);

        if (matches.Count == 0)
        {
            matches = Find(markup, plain, WebUtility.HtmlEncode(text));
        }

        // Words a visitor reads together can be in several elements.
        if (matches.Count == 0)
        {
            var visible = Remove(markup, TagPattern());
            matches = Find(markup, visible, text);

            if (matches.Count == 0)
            {
                matches = Find(markup, visible, WebUtility.HtmlEncode(text));
            }
        }

        return matches;
    }

    private static List<ThemePageMatch> Find(string markup, (string Text, List<int> Offsets) searched, string text)
    {
        var matches = new Dictionary<string, ThemePageMatch>(StringComparer.Ordinal);
        var ordered = new List<ThemePageMatch>();
        var marks = MarkPattern().Matches(markup);
        var open = new List<int>();
        var next = 0;

        for (var index = searched.Text.IndexOf(text, StringComparison.OrdinalIgnoreCase);
            index >= 0;
            index = searched.Text.IndexOf(text, index + text.Length, StringComparison.OrdinalIgnoreCase))
        {
            var offset = searched.Offsets[index];

            while (next < marks.Count && marks[next].Index < offset)
            {
                Follow(open, marks[next++]);
            }

            var key = string.Join(',', open);

            if (matches.TryGetValue(key, out var existing))
            {
                existing.Times++;

                continue;
            }

            var from = Math.Max(0, offset - ContextLength);
            var match = new ThemePageMatch
            {
                Templates = open.AsEnumerable().Reverse().ToArray(),
                Markup = markup[from..Math.Min(markup.Length, searched.Offsets[index + text.Length - 1] + ContextLength)],
                Times = 1,
            };

            matches.Add(key, match);
            ordered.Add(match);
        }

        return ordered;
    }

    // Leaves out what the pattern matches, and remembers where each character that is left was.
    private static (string Text, List<int> Offsets) Remove(string markup, Regex pattern)
    {
        var text = new StringBuilder(markup.Length);
        var offsets = new List<int>(markup.Length);
        var position = 0;

        foreach (Match match in pattern.Matches(markup))
        {
            Copy(match.Index);
            position = match.Index + match.Length;
        }

        Copy(markup.Length);

        return (text.ToString(), offsets);

        void Copy(int end)
        {
            for (var i = position; i < end; i++)
            {
                // Two spaces with an element between them read as one.
                if (markup[i] == ' ' && text.Length > 0 && text[^1] == ' ')
                {
                    continue;
                }

                text.Append(markup[i]);
                offsets.Add(i);
            }
        }
    }

    private static void Follow(List<int> open, Match mark)
    {
        var id = int.Parse(mark.Groups["id"].ValueSpan);

        if (!mark.Groups["end"].Success)
        {
            open.Add(id);
        }
        else if (open.LastIndexOf(id) is var index and >= 0)
        {
            open.RemoveRange(index, open.Count - index);
        }
    }

    /// <summary>
    /// Describes a template of a page for the model.
    /// </summary>
    /// <param name="template">The template.</param>
    public static object Describe(ThemeRenderedTemplate template)
        => new
        {
            template.Id,
            template.Name,
            template.Source,
            DrawnByCode = template.IsDrawnByCode ? true : (bool?)null,
            MoreSpecificNames = NullIfEmpty(template.MoreSpecificNames),
            ModelProperties = NullIfEmpty(template.ModelProperties),
            Wrappers = NullIfEmpty(template.Wrappers),
            Place = template.Place switch
            {
                ThemeRenderedPlace.Head => "the head of the page",
                ThemeRenderedPlace.Value => "inside an attribute, the title, a script or an SVG drawing",
                ThemeRenderedPlace.Nothing => "drew nothing on this page",
                _ => null,
            },
        };

    private static IReadOnlyList<T> NullIfEmpty<T>(IReadOnlyList<T> values)
        => values is { Count: > 0 } ? values : null;

    [GeneratedRegex("<!--(?<end>/)?(?<id>[0-9]+)-->")]
    private static partial Regex MarkPattern();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpacePattern();
}
