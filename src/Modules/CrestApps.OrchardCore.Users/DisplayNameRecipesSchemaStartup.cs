using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Users.Schemas;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users;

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
