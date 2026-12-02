using CrestApps.OrchardCore.AI.Agent.Recipes;
using CrestApps.OrchardCore.AI.Agent.TenantFeatureProfiles;
using CrestApps.OrchardCore.AI.Agent.Tenants;
using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Tenant Agent while the Tenants feature is on. The tenant feature profile tools join when Tenant Feature
/// Profiles is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Tenants)]
public sealed class TenantAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "tenant-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TenantAgentStartup(IStringLocalizer<TenantAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Tenant Agent"];
            agent.Description = S["Works with the tenants, the separate sites that run in this application: lists and reads them, creates one and sets it up with a startup recipe, enables, disables, reloads and removes them, and lists and saves the feature profiles that limit which features a tenant can enable. Its tools work only on the Default tenant. Hand it any job about tenants or tenant feature profiles. Pass the tenant name, its URL prefix or host, the recipe, and the admin and database details the user gave."];
            agent.Instructions = """
                You work with the tenants of this application, from the Default tenant.
                - Find a tenant with listTenant and read it with getTenant before you change it.
                - A new site takes two steps: createTenant with a recipe name from listStartupRecipes, then setupTenant with the admin user name, email and password the job gives.
                - removeTenant deletes a tenant for good and only works on one that is disabled or not set up yet. When the tenant is running, say so instead of disabling it unasked.
                - Read the profiles with listTenantFeatureProfiles before saveTenantFeatureProfile. Each rule is Include or Exclude with an expression.
                """;

            agent.AddTools(
                ListTenantTool.TheName,
                GetTenantTool.TheName,
                CreateTenantTool.TheName,
                SetupTenantTool.TheName,
                EnableTenantTool.TheName,
                DisableTenantTool.TheName,
                ReloadTenantTool.TheName,
                RemoveTenantTool.TheName,
                ListStartupRecipesTool.TheName,
                ListTenantFeatureProfilesTool.TheName,
                SaveTenantFeatureProfileTool.TheName);
        });
    }
}
