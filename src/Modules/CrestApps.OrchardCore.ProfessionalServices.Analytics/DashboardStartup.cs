using CrestApps.Core.AI;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Dashboard;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Migrations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics;

/// <summary>
/// The professional services insights widget of the admin dashboard.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AdminDashboard)]
public sealed class DashboardStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<ProfessionalServicesInsightsWidgetMigrations>();
        services.AddContentPart<ProfessionalServicesInsightsWidgetPart>()
            .UseDisplayDriver<ProfessionalServicesInsightsWidgetPartDisplayDriver>();
        services.AddScoped<IAuthorizationHandler, ProfessionalServicesInsightsWidgetAuthorizationHandler>();
    }
}
