using CrestApps.OrchardCore.Banking.BankDebits.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// Imports the settings of bank debits.
/// </summary>
[Feature(BankDebitsConstants.Features.BankDebits)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<BankDebitSettingsRecipeStep>();
    }
}
