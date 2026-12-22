using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Removes what a page would not show from the HTML of a document to sign, before it is hashed, so what the signer
/// sees, what the hash proves and what the certificate prints are the same text.
/// </summary>
internal static class HiddenContent
{
    // Bootstrap's classes that hide an element, which both the site and the admin themes load. One that hides it on some
    // screens only counts too, or two people would read two documents with one hash.
    private static readonly string[] _hidingClasses = ["d-none", "d-sm-none", "d-md-none", "d-lg-none", "d-xl-none", "d-xxl-none", "invisible", "visually-hidden", "visually-hidden-focusable"];

    /// <summary>
    /// Removes the elements that are hidden by <c>display: none</c>, by <c>visibility: hidden</c>, by the <c>hidden</c>
    /// attribute or by one of Bootstrap's classes for it, with everything in them.
    /// </summary>
    /// <param name="html">The sanitized HTML.</param>
    /// <returns>The HTML without them; the same text, to the character, when nothing is hidden.</returns>
    public static string Remove(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return html;
        }

        var body = new HtmlParser().ParseDocument(html).Body;
        var hidden = body.QuerySelectorAll("[style], [hidden], [class]").Where(IsHidden).ToArray();

        if (hidden.Length == 0)
        {
            return html;
        }

        foreach (var element in hidden)
        {
            element.Remove();
        }

        return body.InnerHtml;
    }

    private static bool IsHidden(IElement element)
        => element.HasAttribute("hidden")
            || InlineStyle.Get(element, "display").Contains("none")
            || InlineStyle.Get(element, "visibility").Any(value => value is "hidden" or "collapse")
            || _hidingClasses.Any(element.ClassList.Contains);
}
