using System.Text;

namespace CrestApps.OrchardCore.Seo.LlmsTxt;

/// <summary>
/// Writes an <see cref="LlmsTxtDocument"/> as Markdown, as the llms.txt proposal describes it: one level 1 heading, a
/// block quote summary, free paragraphs, level 2 sections of <c>- [name](url): notes</c> links, and the
/// <c>Optional</c> section last.
/// </summary>
internal static class LlmsTxtWriter
{
    /// <summary>
    /// The title of the section of links that agents may skip, from the proposal.
    /// </summary>
    public const string OptionalSectionTitle = "Optional";

    /// <summary>
    /// Writes the document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="fallbackTitle">The title written when the document has none, such as the site name.</param>
    /// <param name="fullContent">
    /// For <c>llms-full.txt</c>: gives the Markdown written under a link, or <see langword="null"/> to write none.
    /// </param>
    /// <param name="maxCharacters">The most characters written; the rest of the links are left out.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The Markdown.</returns>
    public static async Task<string> WriteAsync(
        LlmsTxtDocument document,
        string fallbackTitle,
        Func<LlmsTxtLink, Task<string>> fullContent = null,
        int maxCharacters = int.MaxValue,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        var builder = new StringBuilder();
        var title = SingleLine(!string.IsNullOrWhiteSpace(document.Title) ? document.Title : fallbackTitle);

        builder.Append("# ").Append(string.IsNullOrEmpty(title) ? "Site" : title).Append('\n');

        var summary = SingleLine(document.Summary);

        if (!string.IsNullOrEmpty(summary))
        {
            builder.Append('\n');
            builder.Append("> ").Append(summary).Append('\n');
        }

        foreach (var detail in document.Details.Where(detail => !string.IsNullOrWhiteSpace(detail)))
        {
            builder.Append('\n');
            builder.Append(DemoteHeadings(detail.Trim())).Append('\n');
        }

        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sections = document.Sections
            .Where(section => !section.Optional)
            .OrderBy(section => section.Order)
            .ToList();

        var optional = document.Sections
            .Where(section => section.Optional)
            .OrderBy(section => section.Order)
            .ToList();

        foreach (var section in sections)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await WriteSectionAsync(builder, SingleLine(section.Title), section.Description, section.Links, written, fullContent, maxCharacters);
        }

        if (optional.Count > 0)
        {
            // The proposal has one Optional section; the optional sections' links are written in it, in their order.
            await WriteSectionAsync(
                builder,
                OptionalSectionTitle,
                description: null,
                optional.SelectMany(section => section.Links).ToList(),
                written,
                fullContent,
                maxCharacters);
        }

        return builder.ToString().TrimEnd() + "\n";
    }

    /// <summary>
    /// Writes one link as a Markdown list item.
    /// </summary>
    /// <param name="link">The link.</param>
    /// <returns>The list item, or <see langword="null"/> when the link has no URL.</returns>
    public static string WriteLink(LlmsTxtLink link)
    {
        var url = !string.IsNullOrWhiteSpace(link.MarkdownUrl)
            ? link.MarkdownUrl
            : link.Url;

        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var title = EscapeLinkText(SingleLine(link.Title));

        if (string.IsNullOrEmpty(title))
        {
            title = url;
        }

        if (!string.IsNullOrWhiteSpace(link.Culture))
        {
            title = $"{title} ({SingleLine(link.Culture)})";
        }

        var item = $"- [{title}]({EscapeUrl(url)})";
        var notes = SingleLine(link.Notes);

        return string.IsNullOrEmpty(notes)
            ? item
            : $"{item}: {notes}";
    }

    /// <summary>
    /// Parses the key links an administrator typed, one Markdown list item per line:
    /// <c>[Title](/path): notes</c>, with or without the leading dash.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The links, with the URL as typed.</returns>
    public static IEnumerable<LlmsTxtLink> ParseLinks(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            yield break;
        }

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();

            if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
            {
                line = line[2..].TrimStart();
            }

            if (!line.StartsWith('['))
            {
                continue;
            }

            var titleEnd = line.IndexOf("](", StringComparison.Ordinal);

            if (titleEnd < 1)
            {
                continue;
            }

            var urlEnd = line.IndexOf(')', titleEnd + 2);

            if (urlEnd < 0)
            {
                continue;
            }

            var url = line[(titleEnd + 2)..urlEnd].Trim();

            if (string.IsNullOrEmpty(url))
            {
                continue;
            }

            var rest = line[(urlEnd + 1)..].Trim();

            yield return new LlmsTxtLink
            {
                Title = line[1..titleEnd].Trim(),
                Url = url,
                Notes = rest.StartsWith(':')
                    ? rest[1..].Trim()
                    : null,
            };
        }
    }

    private static async Task WriteSectionAsync(
        StringBuilder builder,
        string title,
        string description,
        IList<LlmsTxtLink> links,
        HashSet<string> written,
        Func<LlmsTxtLink, Task<string>> fullContent,
        int maxCharacters)
    {
        var lines = new List<(LlmsTxtLink Link, string Line)>();

        foreach (var link in links)
        {
            var line = WriteLink(link);

            if (line is null || !written.Add(link.Url ?? link.MarkdownUrl))
            {
                continue;
            }

            lines.Add((link, line));
        }

        if (lines.Count == 0 && string.IsNullOrWhiteSpace(description))
        {
            return;
        }

        if (builder.Length >= maxCharacters)
        {
            return;
        }

        builder.Append('\n');
        builder.Append("## ").Append(string.IsNullOrEmpty(title) ? "Pages" : title).Append('\n');

        if (!string.IsNullOrWhiteSpace(description))
        {
            builder.Append('\n');
            builder.Append(DemoteHeadings(description.Trim())).Append('\n');
        }

        if (lines.Count > 0 && fullContent is null)
        {
            builder.Append('\n');

            foreach (var (_, line) in lines)
            {
                builder.Append(line).Append('\n');
            }

            return;
        }

        foreach (var (link, line) in lines)
        {
            if (builder.Length >= maxCharacters)
            {
                return;
            }

            builder.Append('\n');
            builder.Append(line).Append('\n');

            var content = await fullContent(link);

            if (string.IsNullOrWhiteSpace(content))
            {
                continue;
            }

            // A page's own headings must not end the section or the file, so they start at level 3.
            var markdown = DemoteHeadings(content.Trim());
            var room = maxCharacters - builder.Length;

            if (room <= 0)
            {
                return;
            }

            builder.Append('\n');
            builder.Append(markdown.Length > room ? markdown[..room].TrimEnd() + " …" : markdown).Append('\n');
        }
    }

    /// <summary>
    /// Pushes Markdown headings of levels 1 and 2 down to level 3, so text written inside a section cannot start a new
    /// section of the file.
    /// </summary>
    /// <param name="markdown">The Markdown.</param>
    /// <returns>The Markdown with no heading above level 3.</returns>
    internal static string DemoteHeadings(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var inFence = false;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.TrimStart();

            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;

                continue;
            }

            if (inFence)
            {
                continue;
            }

            if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                lines[i] = "###" + trimmed[1..];
            }
            else if (trimmed.StartsWith("## ", StringComparison.Ordinal))
            {
                lines[i] = "###" + trimmed[2..];
            }
        }

        return string.Join('\n', lines);
    }

    private static string SingleLine(string text)
        => string.IsNullOrWhiteSpace(text)
            ? null
            : string.Join(' ', text.Split((char[])['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static string EscapeLinkText(string text)
        => text?
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("[", "\\[", StringComparison.Ordinal)
            .Replace("]", "\\]", StringComparison.Ordinal);

    private static string EscapeUrl(string url)
        => url
            .Trim()
            .Replace(" ", "%20", StringComparison.Ordinal)
            .Replace("(", "%28", StringComparison.Ordinal)
            .Replace(")", "%29", StringComparison.Ordinal);
}
