using System.Security.Claims;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// The scheduled work of one kind (project tasks, tickets with planned dates, field visits), registered by the module
/// that owns it with <c>AddWorkItemSource&lt;T&gt;(kind)</c> in a startup that requires Resource Planning (plan A1).
/// Resource planning reads every piece of work through it and never reads the module's records: each source returns
/// the work of the people asked for, and decides through its own access service which of it the viewer may see; the
/// rest comes back masked (<see cref="WorkItemSummary.Mask"/>) so it still counts as busy time.
/// </summary>
public interface IWorkItemSource
{
    /// <summary>
    /// Gets the kind of work, the <see cref="Records.RecordRef.Kind"/> of its records, such as <c>ProjectTask</c>.
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// Gets the name of the work people see, such as <em>Project tasks</em>.
    /// </summary>
    LocalizedString DisplayName { get; }

    /// <summary>
    /// Gets the kind of record the source's work belongs to (its <see cref="WorkItemSummary.Parent"/>), such as
    /// <c>Project</c>, so the board can narrow to one; <see langword="null"/> when the work belongs to none.
    /// </summary>
    string ParentKind => null;

    /// <summary>
    /// Gets the name of <see cref="ParentKind"/>, such as <em>Project</em>.
    /// </summary>
    LocalizedString ParentDisplayName => null;

    /// <summary>
    /// Lists the work of a period: what is assigned to the people the query names, and the role demands when it asks
    /// for them, at most <see cref="ResourcePlanningConstants.MaxWorkItems"/>.
    /// </summary>
    /// <param name="query">The period, the people and the filters.</param>
    /// <param name="viewer">Who looks, or <see langword="null"/> for a background check, which sees every item masked.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The work, masked where the viewer may not see it.</returns>
    Task<IReadOnlyList<WorkItemSummary>> ListAsync(WorkItemQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets pieces of work by id, such as the work items of allocations.
    /// </summary>
    /// <param name="ids">The ids, in this source's kind.</param>
    /// <param name="viewer">Who looks, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The work found, masked where the viewer may not see it.</returns>
    Task<IReadOnlyList<WorkItemSummary>> GetAsync(IReadOnlyCollection<string> ids, ClaimsPrincipal viewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds open work the viewer may see by number or title, for pickers.
    /// </summary>
    /// <param name="text">What to look for.</param>
    /// <param name="viewer">Who looks.</param>
    /// <param name="take">The most items to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The work found; never a masked item.</returns>
    Task<IReadOnlyList<WorkItemSummary>> SearchAsync(string text, ClaimsPrincipal viewer, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives a piece of work to a person through the module's own service, such as when a role demand is filled.
    /// </summary>
    /// <param name="id">The work's id.</param>
    /// <param name="person">The person.</param>
    /// <param name="actor">Who assigns it; the module checks they may.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What became of it; <see cref="WorkItemAssignResult.NotSupported"/> for a source that can't assign.</returns>
    Task<WorkItemAssignResult> AssignAsync(string id, WorkItemPerson person, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
        => Task.FromResult(WorkItemAssignResult.NotSupported);
}
