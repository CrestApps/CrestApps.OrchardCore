using CrestApps.OrchardCore.TenantHierarchy.Core.Provisioning;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Services;

/// <content>
/// Where the data of a child tenant is.
/// </content>
public sealed partial class TenantHierarchyBroker
{
    // What describes a child tenant. A setting that isn't here may be a secret a host's administrator put there.
    private static readonly string[] _describingSettings =
    [
        "RequestUrlHost",
        "RequestUrlPrefix",
        "RecipeName",
        "DatabaseProvider",
        "Schema",
        "TablePrefix",
        TenantHierarchyConstants.SettingsKeys.Role,
        TenantHierarchyConstants.SettingsKeys.Slug,
        TenantHierarchyConstants.SettingsKeys.EntryId,
        TenantHierarchyConstants.SettingsKeys.DisplayName,
        TenantHierarchyConstants.SettingsKeys.ParentTenant,
        TenantHierarchyConstants.SettingsKeys.ParentTenantId,
        TenantHierarchyConstants.SettingsKeys.Policy,
        TenantHierarchyConstants.SettingsKeys.DeniedLocalPermissions,
        TenantHierarchyConstants.SettingsKeys.BlockedFeatures,
        TenantHierarchyConstants.SettingsKeys.DatabaseStrategy,
        TenantHierarchyConstants.SettingsKeys.DatabasePool,
        TenantHierarchyConstants.SettingsKeys.Plan,
        TenantHierarchyConstants.SettingsKeys.FeatureProfile,
        TenantHierarchyConstants.SettingsKeys.Features,
        TenantHierarchyConstants.SettingsKeys.Description,
        TenantHierarchyConstants.SettingsKeys.Category,
    ];

    /// <inheritdoc/>
    public async Task<ChildTenantData> GetChildDataAsync(string entryId, CancellationToken cancellationToken = default)
    {
        EnsureParent();
        cancellationToken.ThrowIfCancellationRequested();

        var (_, child) = await ResolveChildAsync(entryId);

        if (child is null || child.IsUninitialized() || child.IsInitializing())
        {
            return null;
        }

        var shellOptions = _serviceProvider.GetRequiredService<IOptions<ShellOptions>>().Value;
        var data = new ChildTenantData
        {
            TenantName = child.Name,
            Folder = Path.Combine(shellOptions.ShellsApplicationDataPath, shellOptions.ShellsContainerName, child.Name),
            DatabaseProvider = child["DatabaseProvider"],
            Schema = child["Schema"],
            TablePrefix = child["TablePrefix"],

            // A SQLite file is in the folder of its tenant, and the settings don't name it.
            ConnectionString = string.Equals(child["DatabaseProvider"], DatabaseProviderNames.Sqlite, StringComparison.OrdinalIgnoreCase)
                ? SqliteHelper.GetConnectionString(_serviceProvider.GetRequiredService<IOptions<SqliteOptions>>().Value, shellOptions, child)
                : child["ConnectionString"],
        };

        foreach (var key in _describingSettings)
        {
            if (child[key] is { Length: > 0 } value)
            {
                data.Settings[key] = value;
            }
        }

        return data;
    }
}
