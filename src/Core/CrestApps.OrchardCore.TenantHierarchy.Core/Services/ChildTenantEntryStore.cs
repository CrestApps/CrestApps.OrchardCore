using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core.Indexes;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Services;

/// <summary>
/// Stores the registry of child tenants in the database of the current parent tenant.
/// </summary>
public sealed class ChildTenantEntryStore
{
    private const string Collection = TenantHierarchyConstants.CollectionName;

    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantEntryStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session of the parent tenant.</param>
    public ChildTenantEntryStore(ISession session)
    {
        _session = session;
    }

    /// <summary>
    /// Finds an entry by its identifier.
    /// </summary>
    /// <param name="entryId">The entry identifier.</param>
    public Task<ChildTenantEntry> FindByEntryIdAsync(string entryId)
    {
        if (string.IsNullOrEmpty(entryId))
        {
            return Task.FromResult<ChildTenantEntry>(null);
        }

        return _session.Query<ChildTenantEntry, ChildTenantEntryIndex>(index => index.EntryId == entryId, Collection)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// Finds an entry by the tenant identifier of its child tenant.
    /// </summary>
    /// <param name="tenantId">The tenant identifier.</param>
    public Task<ChildTenantEntry> FindByTenantIdAsync(string tenantId)
    {
        if (string.IsNullOrEmpty(tenantId))
        {
            return Task.FromResult<ChildTenantEntry>(null);
        }

        return _session.Query<ChildTenantEntry, ChildTenantEntryIndex>(index => index.TenantId == tenantId, Collection)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// Finds an entry by its slug.
    /// </summary>
    /// <param name="slug">The slug.</param>
    public Task<ChildTenantEntry> FindBySlugAsync(string slug)
    {
        if (string.IsNullOrEmpty(slug))
        {
            return Task.FromResult<ChildTenantEntry>(null);
        }

        return _session.Query<ChildTenantEntry, ChildTenantEntryIndex>(index => index.Slug == slug, Collection)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// Finds an entry by the opaque tenant name of its child tenant.
    /// </summary>
    /// <param name="tenantName">The tenant name.</param>
    public Task<ChildTenantEntry> FindByTenantNameAsync(string tenantName)
    {
        if (string.IsNullOrEmpty(tenantName))
        {
            return Task.FromResult<ChildTenantEntry>(null);
        }

        return _session.Query<ChildTenantEntry, ChildTenantEntryIndex>(index => index.TenantName == tenantName, Collection)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// Finds the entry an automated request created.
    /// </summary>
    /// <param name="creationKey">The key of the request.</param>
    public Task<ChildTenantEntry> FindByCreationKeyAsync(string creationKey)
    {
        if (string.IsNullOrEmpty(creationKey))
        {
            return Task.FromResult<ChildTenantEntry>(null);
        }

        return _session.Query<ChildTenantEntry, ChildTenantEntryIndex>(index => index.CreationKey == creationKey, Collection)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// Lists the child tenants that belong to a record, ordered by display name.
    /// </summary>
    /// <param name="owner">The record.</param>
    public async Task<IReadOnlyList<ChildTenantEntry>> ListByOwnerAsync(RecordRef owner)
    {
        if (owner.IsEmpty)
        {
            return [];
        }

        var kind = OwnerReference.GetKindKey(owner);
        var id = owner.Id;
        var entries = await _session.Query<ChildTenantEntry, ChildTenantEntryIndex>(index => index.OwnerKind == kind && index.OwnerId == id, Collection)
            .OrderBy(index => index.DisplayName)
            .ListAsync();

        // SQL Server and MySQL compare text without regard to case, and two ids that differ in case are two records.
        return [.. entries.Where(entry => OwnerReference.AreSame(entry.Owner, owner))];
    }

    /// <summary>
    /// Reads an entry from the database again, past the copy this session loaded earlier, to see what another request
    /// saved in the meantime. Call it once the lock on the child tenant is held, and with nothing unsaved on the entry.
    /// </summary>
    /// <param name="entryId">The entry identifier.</param>
    public async Task<ChildTenantEntry> ReloadAsync(string entryId)
    {
        var loaded = await FindByEntryIdAsync(entryId);

        if (loaded is null)
        {
            return null;
        }

        _session.Detach(loaded, Collection);

        return await FindByEntryIdAsync(entryId);
    }

    /// <summary>
    /// Finds the entries with the given identifiers.
    /// </summary>
    /// <param name="entryIds">The entry identifiers.</param>
    public async Task<IReadOnlyList<ChildTenantEntry>> GetAsync(IEnumerable<string> entryIds)
    {
        var ids = entryIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct().ToArray() ?? [];

        if (ids.Length == 0)
        {
            return [];
        }

        return await _session.Query<ChildTenantEntry, ChildTenantEntryIndex>(index => index.EntryId.IsIn(ids), Collection)
            .ListAsync();
    }

    /// <summary>
    /// Lists every entry, ordered by display name. A parent owns at most the number of child tenants its policy allows.
    /// </summary>
    public Task<IReadOnlyList<ChildTenantEntry>> ListAsync()
    {
        return _session.Query<ChildTenantEntry, ChildTenantEntryIndex>(Collection)
            .OrderBy(index => index.DisplayName)
            .ListAsync();
    }

    /// <summary>
    /// Counts the entries.
    /// </summary>
    public Task<int> CountAsync()
    {
        return _session.QueryIndex<ChildTenantEntryIndex>(collection: Collection).CountAsync();
    }

    /// <summary>
    /// Lists the entries pending removal whose retention ended.
    /// </summary>
    /// <param name="utcNow">The current time.</param>
    public Task<IReadOnlyList<ChildTenantEntry>> ListDueForRemovalAsync(DateTime utcNow)
    {
        var status = nameof(ChildTenantStatus.PendingRemoval);

        return _session.Query<ChildTenantEntry, ChildTenantEntryIndex>(
            index => index.Status == status && index.RetainUntilUtc <= utcNow,
            Collection)
            .Take(50)
            .ListAsync();
    }

    /// <summary>
    /// Lists the entries whose creation or removal has not ended: those that were created before a time and are still
    /// being set up, and those being removed. The ones another request works on right now are among them.
    /// </summary>
    /// <param name="createdBeforeUtc">The time.</param>
    public Task<IReadOnlyList<ChildTenantEntry>> ListUnfinishedAsync(DateTime createdBeforeUtc)
    {
        var provisioning = nameof(ChildTenantStatus.Provisioning);
        var removing = nameof(ChildTenantStatus.Removing);

        return _session.Query<ChildTenantEntry, ChildTenantEntryIndex>(
            index => (index.Status == provisioning && index.CreatedUtc <= createdBeforeUtc) || index.Status == removing,
            Collection)
            .Take(50)
            .ListAsync();
    }

    /// <summary>
    /// Lists the entries whose setup account may still be able to sign in although their setup is not under way.
    /// </summary>
    public Task<IReadOnlyList<ChildTenantEntry>> ListWithOpenSetupAccountAsync()
    {
        var provisioning = nameof(ChildTenantStatus.Provisioning);

        return _session.Query<ChildTenantEntry, ChildTenantEntryIndex>(
            index => index.IsSetupAccountOpen == true && index.Status != provisioning,
            Collection)
            .ListAsync();
    }

    /// <summary>
    /// Saves an entry.
    /// </summary>
    /// <param name="entry">The entry.</param>
    public Task SaveAsync(ChildTenantEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return _session.SaveAsync(entry, checkConcurrency: false, Collection);
    }

    /// <summary>
    /// Deletes an entry.
    /// </summary>
    /// <param name="entry">The entry.</param>
    public void Delete(ChildTenantEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        _session.Delete(entry, Collection);
    }

    /// <summary>
    /// Commits the pending changes of the session.
    /// </summary>
    public Task SaveChangesAsync()
        => _session.SaveChangesAsync();
}
