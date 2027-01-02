using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

/// <summary>
/// Describes an account's portal setting to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IContentSchemaDefinition, ProfessionalServicesPortalAccountPartSchemaDefinition>();
}
