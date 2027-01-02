using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// The child tenants of this parent tenant are the sites that are backed up. A suspended one is as well, as nobody knows
/// yet whether it comes back.
/// </summary>
internal sealed class ChildTenantBackupSubjects : ISiteBackupSubjects
{
    private readonly ITenantHierarchyBroker _broker;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantBackupSubjects"/> class.
    /// </summary>
    /// <param name="broker">Reaches the child tenants.</param>
    public ChildTenantBackupSubjects(ITenantHierarchyBroker broker)
    {
        _broker = broker;
    }

    /// <summary>
    /// Describes a child tenant.
    /// </summary>
    /// <param name="child">The child tenant.</param>
    /// <returns>The site, or <see langword="null"/> when there is nothing to back up.</returns>
    public static SiteBackupSubject Describe(ChildTenantInfo child)
        => child?.State is ChildTenantRuntimeState.Running or ChildTenantRuntimeState.Suspended
            ? new SiteBackupSubject(
                child.Entry.EntryId,
                child.Entry.DisplayName,
                GetLimit(child.Entry, SiteBackupsConstants.PlanLimits.BackupEveryHours),
                GetLimit(child.Entry, SiteBackupsConstants.PlanLimits.BackupKeepDays))
            : null;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SiteBackupSubject>> ListAsync(CancellationToken cancellationToken = default)
        => [.. (await _broker.ListChildrenAsync()).Select(Describe).Where(subject => subject is not null)];

    /// <inheritdoc/>
    public async Task<SiteBackupSubject> FindAsync(string siteId, CancellationToken cancellationToken = default)
        => Describe(await _broker.GetChildAsync(siteId));

    /// <inheritdoc/>
    public async Task<SiteBackupSource> GetSourceAsync(string siteId, CancellationToken cancellationToken = default)
    {
        if (await FindAsync(siteId, cancellationToken) is not { } subject || await _broker.GetChildDataAsync(siteId, cancellationToken) is not { } data)
        {
            return null;
        }

        return new SiteBackupSource
        {
            SiteId = subject.SiteId,
            Name = subject.Name,
            TenantName = data.TenantName,
            Folder = data.Folder,
            Settings = data.Settings,
            Database = new SiteDatabase
            {
                Provider = data.DatabaseProvider,
                ConnectionString = data.ConnectionString,
                Schema = data.Schema,
                TablePrefix = data.TablePrefix,
            },
        };
    }

    private static long? GetLimit(ChildTenantEntry entry, string kind)
        => entry.Plan?.Limits is { } limits && limits.TryGetValue(kind, out var limit) ? limit : null;
}
