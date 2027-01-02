using CrestApps.OrchardCore.Invoicing.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Describes the billing posting rules recipe and deployment steps and the billing review settings to CrestApps Recipes.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class BillingReviewRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, BillingPostingRulesRecipeStepSchema>();
        services.AddDeploymentStepSchema<BillingPostingRulesDeploymentStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, BillingReviewSettingsSchema>();
    }
}
