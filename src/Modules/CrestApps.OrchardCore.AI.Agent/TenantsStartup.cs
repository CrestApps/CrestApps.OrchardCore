using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Recipes;
using CrestApps.OrchardCore.AI.Agent.Tenants;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers services and configuration for the Tenants feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Tenants)]
public sealed class TenantsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TenantsStartup(IStringLocalizer<TenantsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListStartupRecipesTool>(ListStartupRecipesTool.TheName)
            .WithTitle(S["List startup recipes"])
            .WithDescription(S["Retrieves a list of Orchard Core recipes configured to run at application startup."])
            .WithCategory(S["Tenants management"])
            .AsRead()
            .RequirePermission(TenantPermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<CreateTenantTool>(CreateTenantTool.TheName)
            .WithTitle(S["Create tenant"])
            .WithDescription(S["Creates a new tenant in the Orchard Core application."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .RequirePermission(TenantPermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<GetTenantTool>(GetTenantTool.TheName)
            .WithTitle(S["Get tenant information"])
            .WithDescription(S["Retrieves detailed information about a specific tenant."])
            .WithCategory(S["Tenants management"])
            .AsRead()
            .RequirePermission(TenantPermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<ListTenantTool>(ListTenantTool.TheName)
            .WithTitle(S["List all tenants"])
            .WithDescription(S["Returns information about all tenants in the system."])
            .WithCategory(S["Tenants management"])
            .AsRead()
            .RequirePermission(TenantPermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<EnableTenantTool>(EnableTenantTool.TheName)
            .WithTitle(S["Enable tenant"])
            .WithDescription(S["Enables a tenant that is currently disabled."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .RequirePermission(TenantPermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<DisableTenantTool>(DisableTenantTool.TheName)
            .WithTitle(S["Disable tenant"])
            .WithDescription(S["Disables a tenant that is currently active."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .RequirePermission(TenantPermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<RemoveTenantTool>(RemoveTenantTool.TheName)
            .WithTitle(S["Remove tenant"])
            .WithDescription(S["Removes an existing tenant that can be safely deleted."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .RequirePermission(TenantPermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<ReloadTenantTool>(ReloadTenantTool.TheName)
            .WithTitle(S["Reload tenant"])
            .WithDescription(S["Reloads the configuration and state of an existing tenant."])
            .WithCategory(S["Tenants management"])
            .AsWrite()
            .RequirePermission(TenantPermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<SetupTenantTool>(SetupTenantTool.TheName)
            .WithTitle(S["Setup tenant"])
            .WithDescription(S["Sets up new tenants."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .RequirePermission(TenantPermissions.ManageTenants)
            .Selectable();
    }
}
