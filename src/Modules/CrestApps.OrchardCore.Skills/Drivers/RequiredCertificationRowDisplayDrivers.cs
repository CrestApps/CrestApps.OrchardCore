using CrestApps.OrchardCore.Skills.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Skills.Drivers;

/// <summary>
/// The rows of the required certification list.
/// </summary>
internal sealed class RequiredCertificationRowDisplayDriver : DisplayDriver<RequiredCertificationRow>
{
    public override IDisplayResult Display(RequiredCertificationRow row, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape shape)
        {
            shape.Classes.Add("item");
        }

        return Combine(
            View("RequiredCertificationRow_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("RequiredCertificationRow_Tags_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("RequiredCertificationRow_Buttons_SummaryAdmin", row).Location("Actions:5"),
            View("RequiredCertificationRow_ActionsMenu_SummaryAdmin", row).Location("ActionsMenu:10"));
    }
}

/// <summary>
/// The rows of the compliance list of a required certification: one person and their standing.
/// </summary>
internal sealed class CertificationComplianceRowDisplayDriver : DisplayDriver<CertificationComplianceRow>
{
    public override IDisplayResult Display(CertificationComplianceRow row, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape shape)
        {
            shape.Classes.Add("item");
        }

        return Combine(
            View("CertificationComplianceRow_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("CertificationComplianceRow_Tags_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("CertificationComplianceRow_Buttons_SummaryAdmin", row).Location("Actions:5"));
    }
}
