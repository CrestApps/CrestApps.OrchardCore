using CrestApps.OrchardCore.Seo.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Seo.Drivers;

/// <summary>
/// Renders a page audit as a row of Content › SEO › Pages, in both of its layouts (List and Grid).
/// </summary>
internal sealed class SeoPageAuditDisplayDriver : DisplayDriver<SeoPageAudit>
{
    /// <inheritdoc/>
    public override IDisplayResult Display(SeoPageAudit audit, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = audit.DisplayText?.ToLowerInvariant() ?? string.Empty;
        }

        return Combine(
            View("SeoPageAudit_Fields_SummaryAdmin", audit)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Page:1"),
            View("SeoPageAudit_Grade_SummaryAdmin", audit)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Grade:1"),
            View("SeoPageAudit_Scores_SummaryAdmin", audit)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Scores:1"),
            View("SeoPageAudit_Meta_SummaryAdmin", audit)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Audited:1"),
            View("SeoPageAudit_Buttons_SummaryAdmin", audit).Location("Actions:5"));
    }
}
