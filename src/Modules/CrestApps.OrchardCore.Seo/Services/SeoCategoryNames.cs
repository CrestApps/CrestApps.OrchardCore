using CrestApps.OrchardCore.Seo.Audits;
using Microsoft.AspNetCore.Mvc.Localization;

namespace CrestApps.OrchardCore.Seo.Services;

/// <summary>
/// Names the groups of checks in the admin pages.
/// </summary>
public static class SeoCategoryNames
{
    /// <summary>
    /// Names a group of checks.
    /// </summary>
    /// <param name="localizer">The view localizer.</param>
    /// <param name="category">The group.</param>
    /// <returns>The name.</returns>
    public static LocalizedHtmlString Get(IViewLocalizer localizer, SeoCheckCategory category)
    {
        ArgumentNullException.ThrowIfNull(localizer);

        return category switch
        {
            SeoCheckCategory.Technical => localizer["Crawling and indexing"],
            SeoCheckCategory.Content => localizer["Content"],
            SeoCheckCategory.StructuredData => localizer["Structured data"],
            SeoCheckCategory.Answers => localizer["Answers"],
            SeoCheckCategory.Generative => localizer["Generative engines"],
            _ => localizer["AI access"],
        };
    }
}
