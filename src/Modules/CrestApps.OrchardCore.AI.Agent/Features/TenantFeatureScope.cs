using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.Tenants;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.AI.Agent.Features;

/// <summary>
/// Runs a feature tool on another tenant, as the Tenants page's Features link does from the default tenant (issue 1412,
/// O15): only the default tenant reaches another one, the caller needs the permission to manage tenants as well as the
/// one to manage features, both checked here on the default tenant, and the work runs in the other tenant's scope.
/// </summary>
internal static class TenantFeatureScope
{
    /// <summary>
    /// The JSON schema of the tenant argument the feature tools take.
    /// </summary>
    public const string TenantProperty = """
        "tenant": { "type": "string", "description": "Only from the default tenant: the name of another tenant whose features to act on. Leave it out for this tenant." }
        """;

    /// <summary>
    /// Reads the tenant argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The tenant name, or <see langword="null"/> for the current tenant.</returns>
    public static string ReadTenant(AIFunctionArguments arguments)
        => arguments.TryGetFirstString("tenant", out var tenant) && !string.IsNullOrWhiteSpace(tenant)
            ? tenant.Trim()
            : null;

    /// <summary>
    /// Runs the work on this tenant, or on the named tenant from the default tenant.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="tenant">The other tenant, or <see langword="null"/> for this one.</param>
    /// <param name="work">The work, given the services of the tenant it runs on.</param>
    /// <returns>The work's result, or the refusal.</returns>
    public static async Task<object> RunAsync(IServiceProvider services, string tenant, Func<IServiceProvider, Task<object>> work)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(work);

        if (string.IsNullOrEmpty(tenant))
        {
            return await work(services);
        }

        if (!services.GetRequiredService<ShellSettings>().IsDefaultShell())
        {
            return "Nothing was done: only the default tenant manages the features of another tenant.";
        }

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageTenants))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var shellHost = services.GetRequiredService<IShellHost>();

        if (!shellHost.TryGetSettings(tenant, out var settings))
        {
            return $"Nothing was done: there is no tenant named '{tenant}'. Use {ListTenantTool.TheName} to find it.";
        }

        if (settings.IsDefaultShell())
        {
            return await work(services);
        }

        if (!settings.IsRunning())
        {
            return $"Nothing was done: the tenant '{settings.Name}' is not running, so its features can't be read or changed.";
        }

        object result = null;
        var scope = await shellHost.GetScopeAsync(settings);

        await scope.UsingAsync(async tenantScope => result = await work(tenantScope.ServiceProvider));

        return result;
    }
}
