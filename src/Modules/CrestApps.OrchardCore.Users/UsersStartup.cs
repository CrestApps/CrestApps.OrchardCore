using CrestApps.OrchardCore.Users.Recipes;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes.Services;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Registers services and configuration for the Users feature.
/// </summary>
[RequireFeatures(UserConstants.Features.Users)]
public sealed class UsersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStepHandler, UpdateUserRecipeStepHandler>();
    }
}
