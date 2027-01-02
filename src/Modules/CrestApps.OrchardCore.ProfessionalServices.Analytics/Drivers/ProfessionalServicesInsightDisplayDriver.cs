using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using Microsoft.AspNetCore.Routing;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Drivers;

/// <summary>
/// Shows an insight card in the insights list (List and Grid layouts): its title linked to its record, its reasons and
/// accepted explanation, its badges, and, for a person who may change it, the buttons to dismiss it, mark it handled, open
/// it again or explain it.
/// </summary>
internal sealed class ProfessionalServicesInsightDisplayDriver : DisplayDriver<ProfessionalServicesInsight>
{
    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(ProfessionalServicesInsight insight, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape row)
        {
            row.Classes.Add("item");
            row.Attributes["data-insight-id"] = insight.ItemId;
        }

        var results = new List<IDisplayResult>
        {
            View("ProfessionalServicesInsight_Fields_SummaryAdmin", insight)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ProfessionalServicesInsight_Description_SummaryAdmin", insight)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("ProfessionalServicesInsight_Tags_SummaryAdmin", insight)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
        };

        if (insight.CanManage)
        {
            results.Add(View("ProfessionalServicesInsight_Buttons_SummaryAdmin", insight).Location("Actions:5"));
        }

        return CombineAsync([.. results]);
    }
}

/// <summary>
/// The page of an insight card's record: an agreement, an account, a desk's tickets or the site's tickets.
/// </summary>
public static class ProfessionalServicesInsightLinks
{
    /// <summary>
    /// The route values of the record's page, or <see langword="null"/>.
    /// </summary>
    public static RouteValueDictionary Route(ProfessionalServicesInsight insight)
    {
        ArgumentNullException.ThrowIfNull(insight);

        return insight.SubjectKind switch
        {
            ProfessionalServicesInsightSubjects.Agreement => new RouteValueDictionary
            {
                ["area"] = "CrestApps.OrchardCore.Agreements",
                ["controller"] = "Agreements",
                ["action"] = "Edit",
                ["id"] = insight.SubjectId,
            },
            ProfessionalServicesInsightSubjects.Account => new RouteValueDictionary
            {
                ["area"] = "OrchardCore.Contents",
                ["controller"] = "Admin",
                ["action"] = "Display",
                ["contentItemId"] = insight.SubjectId,
            },
            ProfessionalServicesInsightSubjects.Desk => new RouteValueDictionary
            {
                ["area"] = "CrestApps.OrchardCore.Tickets",
                ["controller"] = "Tickets",
                ["action"] = "Index",
                ["DeskId"] = insight.SubjectId,
            },
            ProfessionalServicesInsightSubjects.Site => new RouteValueDictionary
            {
                ["area"] = "CrestApps.OrchardCore.Tickets",
                ["controller"] = "Tickets",
                ["action"] = "Index",
            },
            _ => null,
        };
    }
}
