using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// Keeps change orders in the Projects collection.
/// </summary>
public sealed class ChangeOrderStore : DocumentCatalog<ChangeOrder, ChangeOrderIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeOrderStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ChangeOrderStore(ISession session)
        : base(session)
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <summary>
    /// Reads a change order as the database holds it now, not the copy this unit of work may have loaded before.
    /// </summary>
    /// <param name="changeOrderId">The change order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or <see langword="null"/> when there is none.</returns>
    public async Task<ChangeOrder> FindCommittedAsync(string changeOrderId, CancellationToken cancellationToken = default)
    {
        if (await FindByIdAsync(changeOrderId, cancellationToken) is not { } tracked)
        {
            return null;
        }

        Session.Detach(tracked, CollectionName);

        return await FindByIdAsync(changeOrderId, cancellationToken);
    }

    /// <summary>
    /// Lists the change orders of a project, newest first.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change orders.</returns>
    public async Task<IReadOnlyList<ChangeOrder>> ListByProjectAsync(string projectId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(projectId)
            ? []
            : await LoadedAsync(await Session.Query<ChangeOrder, ChangeOrderIndex>(index => index.ProjectId == projectId, collection: CollectionName)
                .OrderByDescending(index => index.CreatedUtc)
                .ThenByDescending(index => index.Id)
                .ListAsync(cancellationToken));

    /// <summary>
    /// Lists the decided change orders (approved, applied or rejected), oldest first, such as to find the ones a person
    /// decided for a personal data request.
    /// </summary>
    /// <param name="take">How many at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change orders.</returns>
    public async Task<IReadOnlyList<ChangeOrder>> ListDecidedAsync(int take, CancellationToken cancellationToken = default)
    {
        if (take <= 0)
        {
            return [];
        }

        var decided = new[] { nameof(ChangeOrderStatus.Approved), nameof(ChangeOrderStatus.Applied), nameof(ChangeOrderStatus.Rejected) };

        return await LoadedAsync(await Session.Query<ChangeOrder, ChangeOrderIndex>(index => index.Status.IsIn(decided), collection: CollectionName)
            .OrderBy(index => index.CreatedUtc)
            .ThenBy(index => index.Id)
            .Take(take)
            .ListAsync(cancellationToken));
    }
}
