using System.Globalization;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Removes what a page would not show from the HTML of a document to sign, and shows what a page would show only after a
/// click, before it is hashed, so what the signer sees, what the hash proves and what the certificate prints are the same
/// text.
/// </summary>
internal static class HiddenContent
{
    // Bootstrap's classes that hide an element, which both the site and the admin themes load. One that hides it on some
    // screens only counts too, or two people would read two documents with one hash.
    private static readonly string[] _hidingClasses = ["d-none", "d-sm-none", "d-md-none", "d-lg-none", "d-xl-none", "d-xxl-none", "invisible", "opacity-0", "visually-hidden", "visually-hidden-focusable", "valid-feedback", "invalid-feedback", "valid-tooltip", "invalid-tooltip"];

    // Bootstrap's components whose content is out of sight until someone opens it or a script shows it. The document has no
    // such script, so the signer would never see the content, or not know that it is there. The content is part of the
    // document: it loses the class, and shows.
    private static readonly string[] _closingClasses =
    [
        "collapse", "collapsing", "tab-pane", "fade", "modal", "dropdown-menu", "carousel-item", "toast", "tooltip", "popover", "placeholder", "btn-check",
        "offcanvas", "offcanvas-sm", "offcanvas-md", "offcanvas-lg", "offcanvas-xl", "offcanvas-xxl",
    ];

    /// <summary>
    /// Removes the elements that are hidden by <c>display: none</c>, by <c>visibility: hidden</c>, by <c>opacity: 0</c>, by the <c>hidden</c>
    /// attribute or by one of Bootstrap's classes for it, with everything in them, and opens the ones that a page shows
    /// closed: a <c>details</c> or <c>dialog</c> element, and Bootstrap's components such as a collapsed section or a tab.
    /// </summary>
    /// <param name="html">The sanitized HTML.</param>
    /// <returns>The HTML as the signer sees it; the same text, to the character, when nothing is hidden or closed.</returns>
    public static string Remove(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return html;
        }

        var body = new HtmlParser().ParseDocument(html).Body;
        var hidden = body.QuerySelectorAll("[style], [hidden], [class], datalist, template").Where(IsHidden).ToArray();

        foreach (var element in hidden)
        {
            element.Remove();
        }

        var closed = body.QuerySelectorAll("[class], details, dialog").Where(IsClosed).ToArray();

        foreach (var element in closed)
        {
            Open(element);
        }

        return hidden.Length == 0 && closed.Length == 0 ? html : body.InnerHtml;
    }

    private static bool IsClosed(IElement element)
        => (element.LocalName is "details" or "dialog" && !element.HasAttribute("open"))
            || _closingClasses.Any(element.ClassList.Contains);

    private static void Open(IElement element)
    {
        if (element.LocalName is "details" or "dialog")
        {
            element.SetAttribute("open", string.Empty);
        }

        if (!_closingClasses.Any(element.ClassList.Contains))
        {
            return;
        }

        element.ClassList.Remove(_closingClasses);

        if (element.ClassList.Length == 0)
        {
            element.RemoveAttribute("class");
        }
    }

    private static bool IsHidden(IElement element)
        => element.LocalName is "datalist" or "template"
            || element.HasAttribute("hidden")
            || InlineStyle.Get(element, "display").Contains("none")
            || InlineStyle.Get(element, "visibility").Any(word => word is "hidden" or "collapse")
            || InlineStyle.Get(element, "opacity") is [var opacity] && double.TryParse(opacity.TrimEnd('%'), CultureInfo.InvariantCulture, out var value) && value <= 0
            || _hidingClasses.Any(element.ClassList.Contains);
}
