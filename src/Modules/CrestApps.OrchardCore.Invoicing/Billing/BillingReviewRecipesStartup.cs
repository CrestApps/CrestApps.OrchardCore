using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Imports the billing posting rules with a recipe step.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class BillingReviewRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<BillingPostingRulesRecipeStep>();
}
