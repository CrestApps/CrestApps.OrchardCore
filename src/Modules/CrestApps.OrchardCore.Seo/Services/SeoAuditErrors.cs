using Microsoft.AspNetCore.Mvc.Localization;

namespace CrestApps.OrchardCore.Seo.Services;

/// <summary>
/// Describes why a page could not be audited.
/// </summary>
public static class SeoAuditErrors
{
    /// <summary>
    /// Describes an audit error code.
    /// </summary>
    /// <param name="localizer">The view localizer.</param>
    /// <param name="error">The error code.</param>
    /// <returns>The description.</returns>
    public static LocalizedHtmlString Describe(IViewLocalizer localizer, string error)
    {
        ArgumentNullException.ThrowIfNull(localizer);

        return error switch
        {
            "NoBaseUrl" => localizer["Set the site's base URL in Settings › General, so the audit can open the page."],
            "NoUrl" => localizer["The content item has no URL of its own."],
            "NotPublished" => localizer["The content item is not published."],
            _ => localizer["The page could not be audited."],
        };
    }
}
