using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Opens the tool instances a site already exposed by name, before instances had <c>ExposeToMcp</c> and
/// <c>ExposeToWebMcp</c>, so upgrading keeps them exposed where an administrator listed them.
/// </summary>
public static class AIToolInstanceExposureMigration
{
    /// <summary>
    /// Turns an exposure flag on for each stored instance listed by name.
    /// </summary>
    /// <param name="services">The services of the migration's scope.</param>
    /// <param name="instanceNames">The names listed in the settings; an "expose all" choice does not count.</param>
    /// <param name="expose">Turns the flag on.</param>
    /// <returns>The number of instances changed.</returns>
    public static async Task<int> ExposeListedInstancesAsync(
        IServiceProvider services,
        IEnumerable<string> instanceNames,
        Action<AIToolInstanceAccessMetadata> expose)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(expose);

        var names = new HashSet<string>(
            (instanceNames ?? [])
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name.Trim()),
            StringComparer.OrdinalIgnoreCase);

        // Without the tool instances feature there is nothing to open.
        var catalog = services.GetService<INamedCatalog<AIToolInstance>>();

        if (names.Count == 0 || catalog is null)
        {
            return 0;
        }

        var changed = 0;

        // The settings lists name an instance by its own name or by its function name, as the MCP server and WebMCP
        // match them.
        foreach (var instance in await catalog.GetAllAsync())
        {
            if (instance is null ||
                !(names.Contains(instance.Name ?? string.Empty) || names.Contains(instance.GetFunctionName() ?? string.Empty)))
            {
                continue;
            }

            if (!instance.TryGet<AIToolInstanceAccessMetadata>(out var access))
            {
                access = new AIToolInstanceAccessMetadata();
            }

            expose(access);
            instance.Put(access);

            await catalog.UpdateAsync(instance);
            changed++;
        }

        return changed;
    }
}
