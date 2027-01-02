using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Users.Schemas;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Describes the session policy to CrestApps Recipes.
/// </summary>
[Feature(UsersConstants.Feature.SessionPolicy)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class SessionPolicyRecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, SessionPolicySettingsSchema>();
}
