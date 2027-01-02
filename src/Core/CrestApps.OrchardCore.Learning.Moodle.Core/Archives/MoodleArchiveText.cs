using System.Net;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Makes HTML of what people wrote in Moodle, and words to search of it.
/// </summary>
public static partial class MoodleArchiveText
{
    private const string FormatPlain = "2";
    private const string FormatMarkdown = "4";

    /// <summary>
    /// Makes HTML of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="format">The number Moodle has for its format.</param>
    /// <returns>The HTML, which still has to be sanitized.</returns>
    public static string ToHtml(string text, string format)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        // Plain text and Markdown are shown as they were typed. The other formats are HTML, in which Moodle's own one
        // keeps the line breaks of a text without tags.
        if (format is FormatPlain or FormatMarkdown)
        {
            return BreakLines(WebUtility.HtmlEncode(text.Trim()));
        }

        return BlockPattern().IsMatch(text) ? text : BreakLines(text.Trim());
    }

    /// <summary>
    /// Takes the addresses out of links that led to other pages of Moodle, which would lead nowhere here.
    /// </summary>
    /// <param name="html">The HTML.</param>
    /// <returns>The HTML.</returns>
    public static string DropOwnLinks(string html)
        => string.IsNullOrEmpty(html) ? html : OwnLinkPattern().Replace(html, string.Empty);

    /// <summary>
    /// Gets every word of an item in lower case.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The words.</returns>
    public static string ForSearch(MoodleArchiveItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var texts = item.Posts
            .SelectMany(post => new[] { post.Title, MoodleQuestionMapper.Plain(post.Html) }.Concat(post.Files.Select(file => file.FileName)))
            .Prepend(item.Title)
            .Prepend(item.ActivityTitle)
            .Where(text => !string.IsNullOrWhiteSpace(text));

        return string.Join('\n', texts).ToLowerInvariant();
    }

    private static string BreakLines(string html)
        => "<p>" + LinePattern().Replace(html, "<br />") + "</p>";

    [GeneratedRegex(@"<\s*(p|div|br|ul|ol|table|h[1-6]|blockquote|pre)\b", RegexOptions.IgnoreCase)]
    private static partial Regex BlockPattern();

    [GeneratedRegex(@"\r\n|\r|\n")]
    private static partial Regex LinePattern();

    [GeneratedRegex(@"\shref\s*=\s*(""(?!https?:|mailto:|tel:|#|@@PLUGINFILE@@)[^""]*""|'(?!https?:|mailto:|tel:|#|@@PLUGINFILE@@)[^']*')", RegexOptions.IgnoreCase)]
    private static partial Regex OwnLinkPattern();
}
