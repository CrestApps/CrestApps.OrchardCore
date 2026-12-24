using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Taxation.Deployments;
using CrestApps.OrchardCore.Taxation.Deployments.Steps;
using CrestApps.OrchardCore.Taxation.Recipes;
using CrestApps.OrchardCore.Taxation.Schemas;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Taxation;

/// <summary>
/// Registers recipe schema contributors for the taxation feature.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TaxCategoryRecipeStep>();
        services.AddScoped<IRecipeStep, TaxTypeRecipeStep>();
        services.AddScoped<IRecipeStep, TaxRuleRecipeStep>();
        services.AddScoped<IRecipeStep, MerchantTaxRegistrationRecipeStepSchema>();
        services.AddScoped<IRecipeStep, ExemptionCertificateRecipeStepSchema>();
        services.AddDeploymentStepSchema<MerchantTaxRegistrationDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ExemptionCertificateDeploymentStepSchema>();
        services.AddRecordsDeploymentStepSchema(nameof(TaxCategoryDeploymentStep), "Tax categories", "Exports the tax categories.");
        services.AddRecordsDeploymentStepSchema(nameof(TaxRuleDeploymentStep), "Tax rules", "Exports the tax rules.");
        services.AddRecordsDeploymentStepSchema(nameof(TaxTypeDeploymentStep), "Tax types", "Exports the tax types.");

        services.AddScoped<IContentSchemaDefinition, TaxationPartSchemaDefinition>();
        services.AddScoped<ISiteSettingsSchemaDefinition, TaxOriginSettingsSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, TaxCalculationSettingsSchema>();
    }
}

/// <summary>
/// Registers the schema of the TaxJar settings.
/// </summary>
[Feature(TaxationConstants.Feature.TaxJar)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class TaxJarRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, TaxJarSettingsSchema>();
}

/// <summary>
/// Registers the recipe schemas of tax jurisdictions and tax tables.
/// </summary>
[Feature(TaxationConstants.Feature.Tables)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class TaxTablesRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TaxJurisdictionRecipeStep>();
        services.AddScoped<IRecipeStep, TaxTableRecipeStep>();
        services.AddRecordsDeploymentStepSchema(nameof(TaxJurisdictionDeploymentStep), "Tax jurisdictions", "Exports the tax jurisdictions.");
        services.AddRecordsDeploymentStepSchema(nameof(TaxTableDeploymentStep), "Tax tables", "Exports the tax tables.");
    }
}
