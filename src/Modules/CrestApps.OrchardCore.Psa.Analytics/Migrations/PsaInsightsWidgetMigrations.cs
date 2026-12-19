using CrestApps.OrchardCore.Psa.Analytics.Dashboard;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Psa.Analytics.Migrations;

/// <summary>
/// Adds the PSA insights dashboard widget.
/// </summary>
internal sealed class PsaInsightsWidgetMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;

    public PsaInsightsWidgetMigrations(IContentDefinitionManager contentDefinitionManager)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterPartDefinitionAsync(nameof(PsaInsightsWidgetPart), part => part
            .WithDisplayName("PSA Insights")
            .WithDescription("Shows the most severe open PSA insight cards the viewer may see."));

        await _contentDefinitionManager.AlterTypeDefinitionAsync(PsaInsightsWidgetPart.WidgetType, type => type
            .Stereotype("DashboardWidget")
            .WithDisplayName("PSA Insights")
            .WithDescription("Spikes in ticket volume and agreements at risk, on the admin dashboard, for people who may see the PSA KPIs.")
            .Draftable(false)
            .Versionable(false)
            .WithPart("TitlePart", part => part.WithPosition("0"))
            .WithPart(nameof(PsaInsightsWidgetPart), part => part.WithPosition("1")));

        return 1;
    }
}
