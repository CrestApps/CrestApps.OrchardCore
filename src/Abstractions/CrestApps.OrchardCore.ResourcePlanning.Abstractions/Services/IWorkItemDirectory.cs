using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// Reads work items from every registered <see cref="IWorkItemSource"/>, so the board, the capacity service and the
/// allocation editor need not know which modules are on. It works with no source registered.
/// </summary>
public interface IWorkItemDirectory
{
    /// <summary>
    /// Gets the registered kinds of work and their names, in name order.
    /// </summary>
    /// <returns>The kinds.</returns>
    IReadOnlyList<(string Kind, string DisplayName)> GetKinds();

    /// <summary>
    /// Gets the kinds of record work belongs to (such as projects) and their names, in name order.
    /// </summary>
    /// <returns>The kinds.</returns>
    IReadOnlyList<(string Kind, string DisplayName)> GetParentKinds();

    /// <summary>
    /// Lists the work of a period from every source.
    /// </summary>
    /// <param name="query">The period, the people and the filters.</param>
    /// <param name="viewer">Who looks, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The work, earliest first, masked where the viewer may not see it.</returns>
    Task<IReadOnlyList<WorkItemSummary>> ListAsync(WorkItemQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets pieces of work of any kind by reference.
    /// </summary>
    /// <param name="items">The references.</param>
    /// <param name="viewer">Who looks, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The work found, by reference, masked where the viewer may not see it.</returns>
    Task<IReadOnlyDictionary<RecordRef, WorkItemSummary>> GetAsync(IEnumerable<RecordRef> items, ClaimsPrincipal viewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds open work the viewer may see, by number or title, in every source or one kind.
    /// </summary>
    /// <param name="text">What to look for.</param>
    /// <param name="kind">The kind, or <see langword="null"/> for every kind.</param>
    /// <param name="viewer">Who looks.</param>
    /// <param name="take">The most items to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The work found.</returns>
    Task<IReadOnlyList<WorkItemSummary>> SearchAsync(string text, string kind, ClaimsPrincipal viewer, int take = 20, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives a piece of work to a person through its source.
    /// </summary>
    /// <param name="item">The work.</param>
    /// <param name="person">The person.</param>
    /// <param name="actor">Who assigns it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What became of it.</returns>
    Task<WorkItemAssignResult> AssignAsync(RecordRef item, WorkItemPerson person, ClaimsPrincipal actor, CancellationToken cancellationToken = default);
}
