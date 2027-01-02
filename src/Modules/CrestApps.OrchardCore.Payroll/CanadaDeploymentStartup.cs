using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.DataSources;
using CrestApps.OrchardCore.Payroll.Deployments;
using CrestApps.OrchardCore.Payroll.Drivers;
using CrestApps.OrchardCore.Payroll.Migrations;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Navigation;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Settings.Deployment;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Exports records of employment and the file schemas with deployment steps.
/// </summary>
[Feature(PayrollConstants.Features.Canada)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class CanadaDeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<RecordsOfEmploymentDeploymentSource, RecordsOfEmploymentDeploymentStep, SummaryDeploymentStepDisplayDriver<RecordsOfEmploymentDeploymentStep>>();
        services.AddSiteSettingsPropertyDeploymentStep<AgencyXmlSchemaSettings, CanadaDeploymentStartup>(
            S => S["Payroll file schemas"],
            S => S["The schema files that check the T4 and record of employment files."]);
    }
}
