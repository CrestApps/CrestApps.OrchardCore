using CrestApps.OrchardCore.Accounts.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Accounts;

/// <summary>
/// Describes the e-mail domains part to CrestApps Recipes.
/// </summary>
[Feature(AccountsConstants.EmailDomainsFeature)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class EmailDomainsRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, AccountEmailDomainsPartSchemaDefinition>();
    }
}
