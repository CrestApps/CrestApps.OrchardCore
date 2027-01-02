using CrestApps.OrchardCore.ProfessionalServices.Analytics.Dashboard;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Migrations;

/// <summary>
/// Adds the professional services insights dashboard widget.
/// </summary>
internal sealed class ProfessionalServicesInsightsWidgetMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;

    public ProfessionalServicesInsightsWidgetMigrations(IContentDefinitionManager contentDefinitionManager)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterPartDefinitionAsync(nameof(ProfessionalServicesInsightsWidgetPart), part => part
            .WithDisplayName("Professional Services Insights")
            .WithDescription("Shows the most severe open professional services insight cards the viewer may see."));

        await _contentDefinitionManager.AlterTypeDefinitionAsync(ProfessionalServicesInsightsWidgetPart.WidgetType, type => type
            .Stereotype("DashboardWidget")
            .WithDisplayName("Professional Services Insights")
            .WithDescription("Spikes in ticket volume and agreements at risk, on the admin dashboard, for people who may see the professional services KPIs.")
            .Draftable(false)
            .Versionable(false)
            .WithPart("TitlePart", part => part.WithPosition("0"))
            .WithPart(nameof(ProfessionalServicesInsightsWidgetPart), part => part.WithPosition("1")));

        return 1;
    }
}
