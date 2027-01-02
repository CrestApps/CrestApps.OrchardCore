using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// Imports approval policies and approval history with recipe steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<ApprovalPoliciesRecipeStep>();
        services.AddRecipeExecutionStep<ApprovalRequestsRecipeStep>();
        services.AddRecipeExecutionStep<ApprovalDelegationsRecipeStep>();
    }
}
