using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Tickets.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets;

/// <summary>
/// Describes what an account is entitled to on its tickets to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, AccountsConstants.Feature)]
public sealed class AccountsRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, TicketAccountPartSchemaDefinition>();
    }
}
