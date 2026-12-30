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
/// Canada Payroll Filings: adds the T4 and RL-1 tax forms as tax form records from the Canada tax forms recipe the first
/// time the feature is on, the DENTALCODE(), LEVY() and LEVYDUE() formula functions, the employer's Canada card
/// and the rates of the employer levies entered on it. The source deductions are Taxation's Canada Income Tax, remitted
/// on the schedule of the employer's CA and CA-QC registrations. Also records of employment, and the agencies' schema
/// files a site was given to check the T4 and record of employment files with.
/// </summary>
[Feature(PayrollConstants.Features.Canada)]
public sealed class CanadaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTaxFormFunctions<CanadaTaxFormFunctions>();
        services.AddDataMigration<CanadaTaxFormsMigrations>();
        services.AddDisplayDriver<Employer, EmployerCanadaDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEmployerTaxValueProvider, CanadaLevyValues>());
        services.TryAddScoped<IAgencyXmlSchemaService, AgencyXmlSchemaService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayrollFilingContributor, CanadaCorrections>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ITaxAgencyProvider, CanadaTaxAgencies>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEmployerTaxAgencyConfigurator, CanadaTaxAgencies>());
        services.AddDisplayDriver<TaxLiabilityPeriod, CanadaRemittanceDisplayDriver>();
        services.AddRecordsOfEmploymentCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RecordOfEmployment>, RecordOfEmploymentHandler>());
        services.AddDataMigration<RecordsOfEmploymentMigrations>()
            .AddIndexProvider<RecordOfEmploymentIndexProvider>();
        services.AddDisplayDriver<RecordOfEmployment, RecordOfEmploymentDisplayDriver>();
        services.AddNavigationProvider<CanadaPayrollAdminMenu>();
    }
}

/// <summary>
/// With Taxation's Canada Income Tax on: an employee of an employer registered with the CRA needs exactly one province
/// of employment.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
[RequireFeatures(TaxationConstants.Feature.IncomeTaxCanada)]
public sealed class CanadaIncomeTaxStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayProfileBlockerProvider, CanadaProvinceOfEmploymentBlockers>());
    }
}

/// <summary>
/// The T4 slips data set and the CRA T4 XML file format, with Data Pipelines Core on.
/// </summary>
[Feature(PayrollConstants.Features.Canada)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class CanadaDataSourcesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IPayrollDataSet, T4SlipsDataSet>();
        services.AddScoped<IPayrollDataSet, Rl1SlipsDataSet>();
        services.AddDataFileFormat<T4XmlDataFileFormat>();
    }
}

/// <summary>
/// Imports records of employment with a recipe step.
/// </summary>
[Feature(PayrollConstants.Features.Canada)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class CanadaRecipesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<RecordsOfEmploymentRecipeStep>();
}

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

/// <summary>
/// Describes the records of employment steps and the file schemas to CrestApps Recipes.
/// </summary>
[Feature(PayrollConstants.Features.Canada)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class CanadaRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, RecordsOfEmploymentRecipeStepSchema>();
        services.AddDeploymentStepSchema<RecordsOfEmploymentDeploymentStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, AgencyXmlSchemaSettingsSchema>();
    }
}
