using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// Manages work roles, and keeps one in use from being deleted.
/// </summary>
public sealed class WorkRoleManager : CatalogManager<WorkRole>, IWorkRoleManager
{
    private readonly WorkRoleStore _store;
    private readonly IEnumerable<IRateUsage> _usages;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkRoleManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="usages">What may use a role.</param>
    /// <param name="logger">The logger.</param>
    public WorkRoleManager(
        WorkRoleStore store,
        IEnumerable<ICatalogEntryHandler<WorkRole>> handlers,
        IEnumerable<IRateUsage> usages,
        ILogger<CatalogManager<WorkRole>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
        _usages = usages;
    }

    /// <inheritdoc/>
    public Task<WorkRole> FindByCodeAsync(string code, CancellationToken cancellationToken = default)
        => _store.FindByCodeAsync(code, cancellationToken);

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> GetUsagesAsync(WorkRole role, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(role);

        return RateUsages.GetAsync(_usages, new RecordRef(RatesConstants.RecordKinds.WorkRole, role.ItemId), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> TryDeleteAsync(WorkRole role, CancellationToken cancellationToken = default)
    {
        var uses = await GetUsagesAsync(role, cancellationToken);

        if (uses.Count == 0)
        {
            await DeleteAsync(role, cancellationToken);
        }

        return uses;
    }
}

/// <summary>
/// Asks every usage what uses a record.
/// </summary>
internal static class RateUsages
{
    /// <summary>
    /// Gets what uses a record.
    /// </summary>
    /// <param name="usages">The usages.</param>
    /// <param name="record">The record.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The usages, empty when nothing uses it.</returns>
    public static async Task<IReadOnlyList<string>> GetAsync(IEnumerable<IRateUsage> usages, RecordRef record, CancellationToken cancellationToken)
    {
        var uses = new List<string>();

        foreach (var usage in usages)
        {
            uses.AddRange(await usage.GetUsagesAsync(record, cancellationToken));
        }

        return uses;
    }
}
