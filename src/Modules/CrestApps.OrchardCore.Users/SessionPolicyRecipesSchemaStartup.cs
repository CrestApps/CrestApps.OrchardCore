using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Users.Schemas;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users;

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
