using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Users.Schemas;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Registers recipe schema contributors for the DisplayName feature.
/// </summary>
[Feature(UsersConstants.Feature.DisplayName)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class DisplayNameRecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, UserFullNamePartSchemaDefinition>();
    }
}
