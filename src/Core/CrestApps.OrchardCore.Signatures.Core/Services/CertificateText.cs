using System.Globalization;
using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Turns the HTML of a signed document into the plain text its certificate prints, without losing what the page showed:
/// table cells stay apart, numbered clauses keep their numbers (start, value, letters and roman numerals, nested lists),
/// a link says where it goes, struck out text says so, and a picture or other embedded content leaves a mark. What an
/// inline style strikes out or numbers another way reads as it does on the page. Only the marks it adds itself, such as
/// a bullet, have a plain form for a font without them; a character of the document is never replaced.
/// </summary>
internal static class CertificateText
{
    // Not collapsed or dropped where the PDF wraps a line, unlike a plain space.
    private const char NoBreakSpace = '\u00A0';

    private const int IndentWidth = 4;

    /// <summary>
    /// Returns an HTML fragment as plain text.
    /// </summary>
    /// <param name="html">The HTML.</param>
    /// <param name="S">The localizer of the marks for what text can't show.</param>
    /// <param name="canWrite">Whether the font writes a mark, or <see langword="null"/> when it writes them all.</param>
    /// <returns>The text, with a blank line between paragraphs.</returns>
    public static string FromHtml(string html, IStringLocalizer S, Func<string, bool> canWrite = null)
    {
        ArgumentNullException.ThrowIfNull(S);

        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var writer = new Writer(S, new Marks(canWrite));

        writer.WriteChildren(new HtmlParser().ParseDocument(html).Body, indent: 0);

        return writer.ToString();
    }

    // The marks the page draws without being characters of the document, each looked up once it is needed.
    private sealed class Marks
    {
        private readonly Func<string, bool> _canWrite;
        private readonly Dictionary<string, string> _chosen = new(StringComparer.Ordinal);

        public Marks(Func<string, bool> canWrite)
        {
            _canWrite = canWrite;
        }

        public string Bullet => Choose("•", "-");

        public string OpeningQuote => Choose("“", "\"");

        public string ClosingQuote => Choose("”", "\"");

        public string Rule => Choose("———", "---");

        private string Choose(string mark, string plain)
        {
            if (!_chosen.TryGetValue(mark, out var chosen))
            {
                chosen = _canWrite is null || _canWrite(mark) ? mark : plain;
                _chosen[mark] = chosen;
            }

            return chosen;
        }
    }

    private sealed class Writer
    {
        private const string LatinLetters = "abcdefghijklmnopqrstuvwxyz";
        private const string GreekLetters = "αβγδεζηθικλμνξοπρστυφχψω";

        private readonly StringBuilder _text = new();
        private readonly StringBuilder _line = new();
        private readonly Marks _marks;
        private readonly IStringLocalizer S;

        // What the next line starts with: the number of a list item once, and the indent on every other line.
        private string _marker;
        private string _indent = string.Empty;
        private int _listDepth;

        // Set inside text that is marked as struck out already, which is marked once.
        private bool _struckOut;

        public Writer(IStringLocalizer stringLocalizer, Marks marks)
        {
            _marks = marks;
            S = stringLocalizer;
        }

        public void WriteChildren(INode node, int indent)
        {
            foreach (var child in node.ChildNodes)
            {
                Write(child, indent);
            }
        }

        public override string ToString()
        {
            EndLine();

            return _text.ToString().Trim();
        }

        private void Write(INode node, int indent)
        {
            if (node is IText text)
            {
                Append(text.Data);

                return;
            }

            if (node is not IElement element)
            {
                return;
            }

            if (IsStruckOut(element))
            {
                WriteStruckOut(element, indent);

                return;
            }

            WriteElement(element, indent);
        }

        private bool IsStruckOut(IElement element)
            => !_struckOut && (IsStruckOutByClass(element) ?? InlineStyle.IsStruckOut(element) ?? element.LocalName is "s" or "strike" or "del");

        // Bootstrap's utilities are important, so they win over the element's own style. When an element has two of them,
        // the one that strikes out wins, because it comes last in Bootstrap's style sheet.
        private static bool? IsStruckOutByClass(IElement element)
            => element.ClassList.Contains("text-decoration-line-through")
                ? true
                : element.ClassList.Contains("text-decoration-underline") || element.ClassList.Contains("text-decoration-none") ? false : null;

        // A block keeps its place between the paragraphs around it.
        private void WriteStruckOut(IElement element, int indent)
        {
            var text = Mark(Flatten(writer => writer.WriteElement(element, indent: 0), struckOut: true));

            if (!IsBlock(element.LocalName))
            {
                Append(text);

                return;
            }

            StartParagraph();
            WithIndent(indent, () => Append(text));
            StartParagraph();
        }

        private string Mark(string struckOut)
            => struckOut.Length == 0 ? string.Empty : S["[struck out: {0}]", struckOut].Value;

        private void WriteElement(IElement element, int indent)
        {
            switch (element.LocalName)
            {
                case "script" or "style" or "template" or "noscript" or "head" or "title":
                    return;

                case "br":
                    EndLine(evenWhenEmpty: true);
                    return;

                case "hr":
                    StartParagraph();
                    Append(_marks.Rule);
                    StartParagraph();
                    return;

                case "ul" or "menu":
                    WriteList(element, indent, ordered: false);
                    return;

                case "ol":
                    WriteList(element, indent, ordered: true);
                    return;

                case "table":
                    WriteTable(element, indent);
                    return;

                case "pre":
                    WritePreformatted(element, indent);
                    return;

                case "blockquote" or "dd":
                    WriteBlock(element, indent + 1);
                    return;

                case "a":
                    WriteLink(element, indent);
                    return;

                case "img" or "svg" or "canvas" or "picture":
                    WriteImage(element);
                    return;

                case "iframe" or "video" or "audio" or "object" or "embed":
                    WriteEmbedded(element);
                    return;

                case "sup":
                    WriteSuperscript(element, indent);
                    return;

                case "q":
                    Append(_marks.OpeningQuote);
                    WriteChildren(element, indent);
                    Append(_marks.ClosingQuote);
                    return;

                case var name when IsBlock(name):
                    WriteBlock(element, indent);
                    return;

                default:
                    WriteChildren(element, indent);
                    return;
            }
        }

        private static bool IsBlock(string name)
            => name is "p" or "div" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "section" or "article" or "header" or "footer" or "main" or "aside" or "nav" or "address" or "figure" or "figcaption" or "fieldset" or "legend" or "details" or "summary" or "dl" or "dt" or "dd" or "center" or "form" or "li" or "ul" or "ol" or "menu" or "table" or "pre" or "blockquote";

        private void WriteBlock(IElement element, int indent)
        {
            StartParagraph();
            WithIndent(indent, () => WriteChildren(element, indent));
            StartParagraph();
        }

        private void WriteList(IElement list, int indent, bool ordered)
        {
            StartParagraph();
            _listDepth++;

            var items = list.Children.Where(child => child.LocalName == "li").ToArray();
            var reversed = ordered && list.HasAttribute("reversed");
            var number = (ordered ? Number(list.GetAttribute("start")) : null) ?? (reversed ? items.Length : 1);

            foreach (var child in list.ChildNodes)
            {
                if (child is not IElement item || item.LocalName != "li")
                {
                    Write(child, indent + 1);

                    continue;
                }

                if (ordered)
                {
                    number = Number(item.GetAttribute("value")) ?? number;
                }

                EndLine();
                EndMarker();

                var marker = Marker(number, MarkerStyle(item) ?? MarkerStyle(list) ?? (ordered ? "decimal" : "disc"));

                _marker = marker.Length == 0 ? null : Indent(indent) + marker + NoBreakSpace;

                WithIndent(indent + 1, () =>
                {
                    if (IsStruckOut(item))
                    {
                        Append(Mark(Flatten(writer => writer.WriteChildren(item, indent: 0), struckOut: true)));
                    }
                    else
                    {
                        WriteChildren(item, indent + 1);
                    }
                });
                EndMarker();

                number += reversed ? -1 : 1;
            }

            _listDepth--;
            StartParagraph();
        }

        // An item that starts with a list of its own, or has nothing in it, still shows its number.
        private void EndMarker()
        {
            if (_marker is not null)
            {
                Flush();
            }
        }

        // A line per row, with the cells apart. A cell over several rows is repeated in each of them, and one over several
        // columns leaves the others empty, so every value stays under its heading.
        private void WriteTable(IElement table, int indent)
        {
            StartParagraph();

            foreach (var caption in table.Children.Where(child => child.LocalName == "caption"))
            {
                Append(Flatten(caption));
                EndLine();
            }

            var spans = new Dictionary<int, (int Rows, string Text)>();

            foreach (var row in Rows(table))
            {
                var cells = new List<string>();

                foreach (var cell in row.Children.Where(child => child.LocalName is "td" or "th"))
                {
                    TakeSpans(spans, cells);

                    var struckOut = IsStruckOut(cell) || IsStruckOut(row) || (row.ParentElement != table && IsStruckOut(row.ParentElement));
                    var text = struckOut
                        ? Mark(Flatten(writer => writer.WriteChildren(cell, indent: 0), struckOut: true))
                        : Flatten(cell);
                    var columns = Math.Clamp(Number(cell.GetAttribute("colspan")) ?? 1, 1, 100);
                    var rows = Math.Clamp(Number(cell.GetAttribute("rowspan")) ?? 1, 1, 1000);

                    for (var column = 0; column < columns; column++)
                    {
                        var value = column == 0 ? text : string.Empty;

                        if (rows > 1)
                        {
                            spans[cells.Count] = (rows - 1, value);
                        }

                        cells.Add(value);
                    }
                }

                TakeSpans(spans, cells);

                if (cells.Count > 0)
                {
                    WithIndent(indent, () => Append(string.Join(" | ", cells)));
                    EndLine();
                }
            }

            StartParagraph();
        }

        private void WritePreformatted(IElement element, int indent)
        {
            StartParagraph();

            WithIndent(indent, () =>
            {
                foreach (var line in element.TextContent.ReplaceLineEndings("\n").Trim('\n').Split('\n'))
                {
                    _line.Append(line.Replace("\t", "    ", StringComparison.Ordinal).Replace(' ', NoBreakSpace));
                    EndLine(evenWhenEmpty: true);
                }
            });

            StartParagraph();
        }

        private void WriteLink(IElement element, int indent)
        {
            WriteChildren(element, indent);

            var address = element.GetAttribute("href")?.Trim();

            if (string.IsNullOrEmpty(address) || address.StartsWith('#'))
            {
                return;
            }

            var shown = Flatten(element);
            var bare = address.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || address.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)
                ? address[(address.IndexOf(':', StringComparison.Ordinal) + 1)..]
                : address;

            if (!string.Equals(shown, bare, StringComparison.OrdinalIgnoreCase) && !string.Equals(shown, address, StringComparison.OrdinalIgnoreCase))
            {
                Append($" ({address})");
            }
        }

        private void WriteImage(IElement element)
        {
            var image = element.LocalName == "picture" ? element.QuerySelector("img") ?? element : element;
            var description = Collapse(image.GetAttribute("alt") ?? image.GetAttribute("aria-label") ?? image.QuerySelector("title")?.TextContent);
            var source = Source(image);

            Append((string.IsNullOrEmpty(description), string.IsNullOrEmpty(source)) switch
            {
                (false, false) => S["[Image: {0} ({1})]", description, source],
                (false, true) => S["[Image: {0}]", description],
                (true, false) => S["[Image: {0}]", source],
                _ => S["[Image]"],
            });
        }

        private void WriteEmbedded(IElement element)
        {
            var source = Source(element) ?? Source(element.QuerySelector("source"));

            Append(string.IsNullOrEmpty(source) ? S["[Embedded content]"] : S["[Embedded content: {0}]", source]);
        }

        // "10" and a raised "2" is a power, not the number 102.
        private void WriteSuperscript(IElement element, int indent)
        {
            if (_line.Length > 0 && char.IsDigit(_line[^1]) && element.TextContent.Trim() is { Length: > 0 } raised && char.IsDigit(raised[0]))
            {
                _line.Append('^');
            }

            WriteChildren(element, indent);
        }

        private string Flatten(IElement element)
            => Flatten(writer => writer.WriteChildren(element, indent: 0), _struckOut);

        private string Flatten(Action<Writer> write, bool struckOut)
        {
            var writer = new Writer(S, _marks)
            {
                _struckOut = struckOut,
            };

            write(writer);

            return string.Join(" / ", writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()));
        }

        private void WithIndent(int indent, Action write)
        {
            var saved = _indent;

            _indent = Indent(indent);
            write();
            EndLine();
            _indent = saved;
        }

        private void Append(string text)
        {
            foreach (var character in text)
            {
                // White space in HTML is one space, and none at the start of a line. A no-break space is a character.
                if (character is ' ' or '\n' or '\r' or '\t' or '\f')
                {
                    if (_line.Length > 0 && _line[^1] != ' ')
                    {
                        _line.Append(' ');
                    }

                    continue;
                }

                _line.Append(character);
            }
        }

        private void EndLine(bool evenWhenEmpty = false)
        {
            if (evenWhenEmpty || !string.IsNullOrWhiteSpace(_line.ToString()))
            {
                Flush();
            }

            _line.Clear();
        }

        private void Flush()
        {
            var line = _line.ToString().TrimEnd(' ');

            _text.Append(line.Length == 0 && _marker is null ? string.Empty : (_marker ?? _indent) + line).Append('\n');
            _line.Clear();
            _marker = null;
        }

        // A blank line before the next text, but not between the number of a clause and its text, nor inside a list.
        private void StartParagraph()
        {
            EndLine();

            if (_marker is not null || _listDepth > 0 || _text.Length == 0 || (_text.Length > 1 && _text[^1] == '\n' && _text[^2] == '\n'))
            {
                return;
            }

            _text.Append('\n');
        }

        private static void TakeSpans(Dictionary<int, (int Rows, string Text)> spans, List<string> cells)
        {
            while (spans.TryGetValue(cells.Count, out var span))
            {
                if (span.Rows <= 1)
                {
                    spans.Remove(cells.Count);
                }
                else
                {
                    spans[cells.Count] = (span.Rows - 1, span.Text);
                }

                cells.Add(span.Text);
            }
        }

        private static IEnumerable<IElement> Rows(IElement table)
            => table.Children.SelectMany(child => child.LocalName switch
            {
                "tr" => [child],
                "thead" or "tbody" or "tfoot" => child.Children.Where(row => row.LocalName == "tr"),
                _ => Enumerable.Empty<IElement>(),
            });

        private static string Source(IElement element)
        {
            var source = (element?.GetAttribute("src") ?? element?.GetAttribute("data"))?.Trim();

            // A picture kept in the text itself has no address worth printing.
            return string.IsNullOrEmpty(source) || source.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? null : source;
        }

        private static string Collapse(string text)
            => string.IsNullOrWhiteSpace(text) ? null : string.Join(' ', text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

        private static string Indent(int indent)
            => new(NoBreakSpace, indent * IndentWidth);

        private static int? Number(string value)
            => int.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var number) ? number : null;

        // The style an element gives its numbers, by its inline style first and then its type attribute, as a browser does.
        private static string MarkerStyle(IElement element)
            => InlineStyle.Get(element, "list-style-type").Concat(InlineStyle.Get(element, "list-style"))
                .FirstOrDefault(word => word is not ("inside" or "outside" or "initial" or "inherit" or "unset" or "revert") && !word.StartsWith("url(", StringComparison.Ordinal))
                ?? element.GetAttribute("type")?.Trim() switch
                {
                    "1" => "decimal",
                    "a" => "lower-alpha",
                    "A" => "upper-alpha",
                    "i" => "lower-roman",
                    "I" => "upper-roman",
                    "disc" or "circle" or "square" => "disc",
                    _ => null,
                };

        // The mark in front of an item, or nothing for an item the page shows without one.
        private string Marker(int number, string style)
            => style switch
            {
                "none" => string.Empty,
                "disc" or "circle" or "square" => _marks.Bullet,
                "lower-alpha" or "lower-latin" when number > 0 => Letters(number, LatinLetters) + ".",
                "upper-alpha" or "upper-latin" when number > 0 => Letters(number, LatinLetters).ToUpperInvariant() + ".",
                "lower-greek" when number > 0 => Letters(number, GreekLetters) + ".",
                "lower-roman" when number is > 0 and < 4000 => Roman(number).ToLowerInvariant() + ".",
                "upper-roman" when number is > 0 and < 4000 => Roman(number) + ".",
                "decimal-leading-zero" => number.ToString("00", CultureInfo.InvariantCulture) + ".",
                _ => number.ToString(CultureInfo.InvariantCulture) + ".",
            };

        private static string Letters(int number, string alphabet)
        {
            var letters = string.Empty;

            while (number > 0)
            {
                number--;
                letters = alphabet[number % alphabet.Length] + letters;
                number /= alphabet.Length;
            }

            return letters;
        }

        private static string Roman(int number)
        {
            ReadOnlySpan<(int Value, string Text)> numerals =
            [
                (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I"),
            ];
            var text = new StringBuilder();

            foreach (var (value, numeral) in numerals)
            {
                while (number >= value)
                {
                    text.Append(numeral);
                    number -= value;
                }
            }

            return text.ToString();
        }
    }
}
