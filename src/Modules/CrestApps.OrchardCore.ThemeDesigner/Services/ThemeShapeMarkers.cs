using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Writes and reads the marks around what each template draws on a page the previewer requests. A mark is letters and
/// digits only, so it stays whole, and breaks nothing, wherever a shape is rendered: in the text of the page, an attribute,
/// the title or a script. It carries what there is to know about the template, so the server that reads the page needs
/// nothing from the one that rendered it.
/// </summary>
internal static class ThemeShapeMarkers
{
    // Stand for the marks while the markup is cleaned up. HTML has no use for these characters.
    private const char OpenMark = '\u0001';
    private const char CloseMark = '\u0002';
    private const char MarkEnd = '\u0003';

    // The elements whose content is text, not markup.
    private static readonly string[] _textElements = ["script", "style", "title", "textarea"];

    /// <summary>
    /// Puts the marks of a template around what it drew.
    /// </summary>
    /// <param name="traceId">The id the marks of the page start with.</param>
    /// <param name="number">The number of the shape on the page.</param>
    /// <param name="template">The template.</param>
    /// <param name="content">What it drew.</param>
    /// <param name="silent">The templates used since the last mark that drew nothing.</param>
    public static string Wrap(string traceId, int number, ThemeRenderedTemplate template, string content, IReadOnlyList<ThemeRenderedTemplate> silent)
    {
        var details = Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(new MarkDetails(template, silent.Count == 0 ? null : silent)));

        return string.Create(CultureInfo.InvariantCulture, $"{traceId}b{number}h{details}z{content}{traceId}e{number}z");
    }

    /// <summary>
    /// Takes the marks out of a page and lists the templates they name, the outer ones first.
    /// </summary>
    /// <param name="html">The page.</param>
    /// <param name="traceId">The id the marks start with, or <see langword="null"/> when the page has none.</param>
    public static MarkedPage Read(string html, string traceId)
    {
        html = StripPlaceholders(html ?? string.Empty);

        if (string.IsNullOrEmpty(traceId))
        {
            return new MarkedPage(html, html, []);
        }

        var clean = new StringBuilder(html.Length);
        var marks = new List<Mark>();
        var templates = new Templates();
        var last = 0;

        foreach (Match match in GetMarkPattern(traceId).Matches(html))
        {
            clean.Append(html, last, match.Index - last);
            last = match.Index + match.Length;

            if (match.Groups["begin"].Success)
            {
                if (ReadDetails(match.Groups["details"].Value) is { } details)
                {
                    marks.Add(new Mark(clean.Length, match.Groups["begin"].Value, templates.Add(details.Template), details.Silent));
                }
            }
            else if (match.Groups["end"].Success)
            {
                marks.Add(new Mark(clean.Length, match.Groups["end"].Value, null, null));
            }
        }

        clean.Append(html, last, html.Length - last);

        var markup = clean.ToString();

        return new MarkedPage(markup, Place(markup, marks, templates), templates.List());
    }

    /// <summary>
    /// Writes the marks of the body as comments. The templates that are open where it starts, such as the layout, are put
    /// around it, and each one that is opened is closed.
    /// </summary>
    /// <param name="before">The page before the body.</param>
    /// <param name="body">The body, as far as it is shown.</param>
    /// <param name="templates">The templates of the page. One that only drew what isn't shown, such as the inside of a drawing, is placed where nothing can mark it.</param>
    public static string WriteBody(string before, string body, IReadOnlyList<ThemeRenderedTemplate> templates)
    {
        var open = new List<string>();
        var written = new HashSet<string>(StringComparer.Ordinal);
        var output = new StringBuilder(body.Length);

        Walk(before, null, open, null);

        foreach (var id in open)
        {
            written.Add(id);
            output.Append("<!--").Append(id).Append("-->");
        }

        Walk(body, output, open, written);

        for (var i = open.Count - 1; i >= 0; i--)
        {
            output.Append("<!--/").Append(open[i]).Append("-->");
        }

        foreach (var template in templates)
        {
            if (template.Place == ThemeRenderedPlace.Body && !written.Contains(template.Id.ToString(CultureInfo.InvariantCulture)))
            {
                template.Place = ThemeRenderedPlace.Value;
            }
        }

        return output.ToString();
    }

    private static void Walk(string markup, StringBuilder output, List<string> open, HashSet<string> written)
    {
        var position = 0;

        while (position < markup.Length)
        {
            var next = markup.AsSpan(position).IndexOfAny(OpenMark, CloseMark);

            if (next < 0)
            {
                output?.Append(markup, position, markup.Length - position);

                return;
            }

            next += position;
            output?.Append(markup, position, next - position);

            var end = markup.IndexOf(MarkEnd, next);
            var id = markup[(next + 1)..end];
            position = end + 1;

            if (markup[next] == OpenMark)
            {
                open.Add(id);
                written?.Add(id);
                output?.Append("<!--").Append(id).Append("-->");

                continue;
            }

            var index = open.LastIndexOf(id);

            if (index < 0)
            {
                continue;
            }

            for (var i = open.Count - 1; i >= index; i--)
            {
                output?.Append("<!--/").Append(open[i]).Append("-->");
            }

            open.RemoveRange(index, open.Count - index);
        }
    }

    // Finds where on the page each mark is, and keeps those in its text.
    private static string Place(string markup, List<Mark> marks, Templates templates)
    {
        var output = new StringBuilder(markup.Length + (marks.Count * 6));
        var scanner = new MarkupScanner(markup);
        var open = new List<(Mark Mark, bool InText, bool InBody)>();
        var copied = 0;

        foreach (var mark in marks)
        {
            scanner.MoveTo(mark.Position);
            output.Append(markup, copied, mark.Position - copied);
            copied = mark.Position;

            if (mark.Template is not null)
            {
                foreach (var silent in mark.Silent ?? [])
                {
                    templates.Add(silent, ThemeRenderedPlace.Nothing);
                }

                open.Add((mark, scanner.IsInText, scanner.IsInBody));

                if (scanner.IsInText)
                {
                    Write(output, OpenMark, mark.Template.Id);
                }

                continue;
            }

            var index = open.FindLastIndex(other => other.Mark.Number == mark.Number);

            if (index < 0)
            {
                continue;
            }

            var (begin, startsInText, startsInBody) = open[index];
            open.RemoveAt(index);

            // The body can start after the template did, as for a layout.
            templates.Place(begin.Template, !startsInText
                ? ThemeRenderedPlace.Value
                : startsInBody || scanner.IsInBody ? ThemeRenderedPlace.Body : ThemeRenderedPlace.Head);

            if (startsInText)
            {
                Write(output, CloseMark, begin.Template.Id);
            }
        }

        // Something cut their output short, such as a filter that shortens text.
        foreach (var (mark, inText, inBody) in open)
        {
            templates.Place(mark.Template, inText ? (inBody ? ThemeRenderedPlace.Body : ThemeRenderedPlace.Head) : ThemeRenderedPlace.Value);
        }

        return output.Append(markup, copied, markup.Length - copied).ToString();
    }

    private static void Write(StringBuilder output, char kind, int id)
        => output.Append(kind).Append(id.ToString(CultureInfo.InvariantCulture)).Append(MarkEnd);

    private static MarkDetails ReadDetails(string details)
    {
        try
        {
            return JsonSerializer.Deserialize<MarkDetails>(Convert.FromHexString(details)) is { Template.Name: not null } read ? read : null;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return null;
        }
    }

    private static string StripPlaceholders(string html)
        => html.AsSpan().IndexOfAny(OpenMark, CloseMark, MarkEnd) < 0
            ? html
            : html.Replace(OpenMark.ToString(), string.Empty, StringComparison.Ordinal)
                .Replace(CloseMark.ToString(), string.Empty, StringComparison.Ordinal)
                .Replace(MarkEnd.ToString(), string.Empty, StringComparison.Ordinal);

    // The last alternative is what is left of a mark that was cut off, such as by a filter that shortens text.
    private static Regex GetMarkPattern(string traceId)
        => new(
            $"{traceId}(?:b(?<begin>[0-9]+)h(?<details>[0-9a-f]+)z|e(?<end>[0-9]+)z)|{traceId[..12]}[0-9a-z]*",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(10));

    /// <summary>
    /// A page without its marks, the same page with those in its text kept for <see cref="WriteBody"/>, and the templates.
    /// </summary>
    internal sealed record MarkedPage(string Html, string Marked, IReadOnlyList<ThemeRenderedTemplate> Templates);

    private sealed record MarkDetails(ThemeRenderedTemplate Template, IReadOnlyList<ThemeRenderedTemplate> Silent);

    private sealed record Mark(int Position, string Number, ThemeRenderedTemplate Template, IReadOnlyList<ThemeRenderedTemplate> Silent);

    // One entry for each template, however often the page uses it. Uses with other specific names are told apart.
    private sealed class Templates
    {
        private readonly Dictionary<string, ThemeRenderedTemplate> _templates = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<ThemeRenderedTemplate> _placed = [];

        public ThemeRenderedTemplate Add(ThemeRenderedTemplate template)
        {
            var key = string.Join('\n', [template.Name, template.Source, .. template.MoreSpecificNames ?? [], "|", .. (template.Wrappers ?? []).Select(wrapper => wrapper.Name)]);

            if (_templates.TryGetValue(key, out var existing))
            {
                return existing;
            }

            template.Id = _templates.Count + 1;
            _templates.Add(key, template);

            return template;
        }

        public void Add(ThemeRenderedTemplate template, ThemeRenderedPlace place)
            => Place(Add(template), place);

        // The first place in the order of the enumeration wins: what the body shows matters most.
        public void Place(ThemeRenderedTemplate template, ThemeRenderedPlace place)
        {
            if (_placed.Add(template) || place < template.Place)
            {
                template.Place = place;
            }
        }

        public ThemeRenderedTemplate[] List()
            => [.. _templates.Values.OrderBy(template => template.Id)];
    }

    // Follows HTML far enough to tell its text from its tags, comments and scripts.
    private sealed class MarkupScanner
    {
        private readonly string _markup;

        private int _position;
        private int _end;
        private string _tag;

        public MarkupScanner(string markup)
        {
            _markup = markup;
            IsInText = true;

            // A page without a body element is a piece of one.
            IsInBody = !markup.Contains("<body", StringComparison.OrdinalIgnoreCase);
        }

        public bool IsInText { get; private set; }

        public bool IsInBody { get; private set; }

        public void MoveTo(int target)
        {
            while (true)
            {
                if (!IsInText)
                {
                    // At the very end of the tag, comment or script, the text goes on.
                    if (target < _end)
                    {
                        return;
                    }

                    _position = _end;
                    IsInText = true;

                    if (_tag is not null)
                    {
                        var tag = _tag;
                        _tag = null;

                        if (tag == "body")
                        {
                            IsInBody = true;
                        }
                        else
                        {
                            var close = _markup.IndexOf("</" + tag, _position, StringComparison.OrdinalIgnoreCase);
                            _end = close < 0 ? _markup.Length + 1 : close;

                            // The end of the content belongs to it: nothing can mark it there either.
                            IsInText = false;

                            if (close >= 0)
                            {
                                _end = GetTagEnd(close);
                            }

                            continue;
                        }
                    }
                }

                var start = _markup.IndexOf('<', _position);

                while (start >= 0 && !StartsTag(start))
                {
                    start = _markup.IndexOf('<', start + 1);
                }

                if (start < 0 || start >= target)
                {
                    return;
                }

                IsInText = false;

                if (string.CompareOrdinal(_markup, start, "<!--", 0, 4) == 0)
                {
                    var close = _markup.IndexOf("-->", start + 4, StringComparison.Ordinal);
                    _end = close < 0 ? _markup.Length + 1 : close + 3;
                }
                else
                {
                    _end = GetTagEnd(start);
                    _tag = GetFollowedTag(start);
                }
            }
        }

        private bool StartsTag(int start)
            => start + 1 < _markup.Length && (char.IsAsciiLetter(_markup[start + 1]) || _markup[start + 1] is '/' or '!' or '?');

        private string GetFollowedTag(int start)
        {
            var end = start + 1;

            while (end < _markup.Length && char.IsAsciiLetterOrDigit(_markup[end]))
            {
                end++;
            }

            var name = _markup[(start + 1)..end].ToLowerInvariant();

            return name == "body" || (_textElements.Contains(name) && !(_end >= 2 && _end <= _markup.Length && _markup[_end - 2] == '/')) ? name : null;
        }

        private int GetTagEnd(int start)
        {
            var quote = '\0';

            for (var i = start + 1; i < _markup.Length; i++)
            {
                var character = _markup[i];

                if (quote != '\0')
                {
                    if (character == quote)
                    {
                        quote = '\0';
                    }
                }
                else if (character is '"' or '\'' && _markup[i - 1] is '=' or ' ')
                {
                    quote = character;
                }
                else if (character == '>')
                {
                    return i + 1;
                }
            }

            return _markup.Length + 1;
        }
    }
}
