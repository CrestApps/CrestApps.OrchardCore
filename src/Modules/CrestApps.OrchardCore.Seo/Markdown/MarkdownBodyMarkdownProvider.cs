using System.Text.RegularExpressions;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Seo.Markdown;

/// <summary>
/// Writes the source of a Markdown body as the item's Markdown, when the source is plain Markdown. A body with Liquid
/// or shortcodes is left to the HTML conversion, which sees them rendered.
/// </summary>
internal sealed partial class MarkdownBodyMarkdownProvider : IContentMarkdownProvider
{
    private const string PartName = "MarkdownBodyPart";

    /// <inheritdoc/>
    public Task<string> GetMarkdownAsync(ContentItem contentItem, CancellationToken cancellationToken)
    {
        var markdown = contentItem.Get<MarkdownBodySource>(PartName)?.Markdown;

        if (string.IsNullOrWhiteSpace(markdown) || NeedsRendering(markdown))
        {
            return Task.FromResult<string>(null);
        }

        var title = contentItem.DisplayText?.Trim();

        // The display shows the title above the body; the Markdown version starts with it too.
        return Task.FromResult(string.IsNullOrEmpty(title) || markdown.TrimStart().StartsWith("# ", StringComparison.Ordinal)
            ? markdown
            : $"# {title}\n\n{markdown.Trim()}");
    }

    /// <summary>
    /// Decides whether Markdown holds Liquid or shortcodes, which only the rendered page resolves.
    /// </summary>
    /// <param name="markdown">The Markdown.</param>
    /// <returns><see langword="true"/> when the source cannot be served as it is.</returns>
    internal static bool NeedsRendering(string markdown)
        => markdown.Contains("{{", StringComparison.Ordinal) ||
            markdown.Contains("{%", StringComparison.Ordinal) ||
            ShortcodePattern().IsMatch(markdown);

    [GeneratedRegex(@"\[/?[a-z_][a-z0-9_]*(\s[^\]\n]*)?\](?![\(\[:])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ShortcodePattern();

    /// <summary>
    /// The part of Orchard Core's Markdown body this provider reads, without a reference to the Markdown module.
    /// </summary>
    private sealed class MarkdownBodySource : ContentPart
    {
        public string Markdown { get; set; }
    }
}
