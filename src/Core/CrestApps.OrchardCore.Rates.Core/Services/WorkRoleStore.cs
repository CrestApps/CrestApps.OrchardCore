using CrestApps.OrchardCore.Rates.Core.Indexes;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// Keeps work roles in the Rates collection.
/// </summary>
public sealed class WorkRoleStore : DocumentCatalog<WorkRole, WorkRoleIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkRoleStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public WorkRoleStore(ISession session)
        : base(session)
    {
        CollectionName = RatesConstants.CollectionName;
    }

    /// <summary>
    /// Finds the work role with a code, whatever its case.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The role, or <see langword="null"/>.</returns>
    public async Task<WorkRole> FindByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        if (WorkRoleCodes.Normalize(code) is not { } normalized)
        {
            return null;
        }

        var role = await Session.Query<WorkRole, WorkRoleIndex>(index => index.Code == normalized, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return role is null ? null : await LoadedAsync(role);
    }

    /// <summary>
    /// Gets whether another work role has a code.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="exceptId">The role being saved.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether another role has it.</returns>
    public async Task<bool> CodeTakenAsync(string code, string exceptId, CancellationToken cancellationToken = default)
    {
        var normalized = WorkRoleCodes.Normalize(code);

        return await Session.QueryIndex<WorkRoleIndex>(index => index.Code == normalized && index.ItemId != exceptId, collection: CollectionName)
            .CountAsync(cancellationToken) > 0;
    }

    /// <summary>
    /// Lists the work roles, by name.
    /// </summary>
    /// <param name="activeOnly">Whether to leave out the roles turned off.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The roles.</returns>
    public async Task<IReadOnlyList<WorkRole>> ListAsync(bool activeOnly, CancellationToken cancellationToken = default)
    {
        var query = activeOnly
            ? Session.Query<WorkRole, WorkRoleIndex>(index => index.Active, collection: CollectionName)
            : Session.Query<WorkRole, WorkRoleIndex>(collection: CollectionName);

        return await LoadedAsync(await query.OrderBy(index => index.Name).ListAsync(cancellationToken));
    }
}

/// <summary>
/// The form work role codes are kept and compared in.
/// </summary>
public static class WorkRoleCodes
{
    /// <summary>
    /// The longest code.
    /// </summary>
    public const int MaxLength = 50;

    /// <summary>
    /// Trims a code and makes it upper case.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The code, or <see langword="null"/> when empty.</returns>
    public static string Normalize(string code)
    {
        var text = code?.Trim();

        return string.IsNullOrEmpty(text) ? null : text.ToUpperInvariant();
    }
}
