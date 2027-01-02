using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Services;

/// <summary>
/// Reads work items from every registered source. It fills in the staff member of an assignee a source knows only by
/// user, and masks again a summary a source marks as not visible, so a source that forgets to clear a field never shows
/// it.
/// </summary>
public sealed class DefaultWorkItemDirectory : IWorkItemDirectory
{
    private readonly Lazy<IEnumerable<IWorkItemSource>> _registeredSources;
    private readonly IStaffMemberManager _staff;
    private readonly ResourcePlanningOptions _options;
    private Dictionary<string, IWorkItemSource> _sources;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultWorkItemDirectory"/> class.
    /// </summary>
    /// <param name="sources">The sources, resolved when used, as a source may reach the directory itself.</param>
    /// <param name="staff">The staff, to find the staff member of a user.</param>
    /// <param name="options">The registered sources.</param>
    public DefaultWorkItemDirectory(Lazy<IEnumerable<IWorkItemSource>> sources, IStaffMemberManager staff, IOptions<ResourcePlanningOptions> options)
    {
        _registeredSources = sources;
        _staff = staff;
        _options = options.Value;
    }

    /// <inheritdoc/>
    public IReadOnlyList<(string Kind, string DisplayName)> GetKinds()
        => [.. Sources.Values
            .Select(source => (source.Kind, source.DisplayName?.Value ?? source.Kind))
            .OrderBy(kind => kind.Item2, StringComparer.CurrentCultureIgnoreCase)];

    /// <inheritdoc/>
    public IReadOnlyList<(string Kind, string DisplayName)> GetParentKinds()
        => [.. Sources.Values
            .Where(source => !string.IsNullOrEmpty(source.ParentKind))
            .Select(source => (source.ParentKind, source.ParentDisplayName?.Value ?? source.ParentKind))
            .DistinctBy(kind => kind.ParentKind, StringComparer.Ordinal)
            .OrderBy(kind => kind.Item2, StringComparer.CurrentCultureIgnoreCase)];

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WorkItemSummary>> ListAsync(WorkItemQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var items = new List<WorkItemSummary>();

        foreach (var source in Sources.Values)
        {
            items.AddRange(await source.ListAsync(query, viewer, cancellationToken));
        }

        await CompleteAsync(items, query.People, cancellationToken);

        return [.. items.OrderBy(item => item.StartUtc).ThenBy(item => item.Item.ToString(), StringComparer.Ordinal)];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<RecordRef, WorkItemSummary>> GetAsync(IEnumerable<RecordRef> items, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        var found = new List<WorkItemSummary>();

        foreach (var group in (items ?? []).Where(item => !item.IsEmpty).Distinct().GroupBy(item => item.Kind, StringComparer.Ordinal))
        {
            if (Sources.TryGetValue(group.Key, out var source))
            {
                found.AddRange(await source.GetAsync([.. group.Select(item => item.Id)], viewer, cancellationToken));
            }
        }

        await CompleteAsync(found, [], cancellationToken);

        return found.GroupBy(item => item.Item).ToDictionary(group => group.Key, group => group.First());
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WorkItemSummary>> SearchAsync(string text, string kind, ClaimsPrincipal viewer, int take = 20, CancellationToken cancellationToken = default)
    {
        var limit = Math.Clamp(take, 1, 100);
        var items = new List<WorkItemSummary>();

        foreach (var source in Sources.Values.Where(source => string.IsNullOrEmpty(kind) || string.Equals(source.Kind, kind, StringComparison.Ordinal)))
        {
            items.AddRange((await source.SearchAsync(text?.Trim(), viewer, limit, cancellationToken)).Where(item => item.CanView));
        }

        return [.. items.OrderBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase).Take(limit)];
    }

    /// <inheritdoc/>
    public Task<WorkItemAssignResult> AssignAsync(RecordRef item, WorkItemPerson person, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(person);

        return !item.IsEmpty && Sources.TryGetValue(item.Kind, out var source)
            ? source.AssignAsync(item.Id, person, actor, cancellationToken)
            : Task.FromResult(WorkItemAssignResult.NotSupported);
    }

    private Dictionary<string, IWorkItemSource> Sources
        => _sources ??= _options.WorkItemSources
            .Select(entry => _registeredSources.Value.FirstOrDefault(source => source.GetType() == entry.Value))
            .Where(source => source is not null)
            .ToDictionary(source => source.Kind, StringComparer.Ordinal);

    // Masks what the viewer may not see, and finds the staff member of each assignee known only by user: first among
    // the people asked for, then in the staff directory.
    private async Task CompleteAsync(List<WorkItemSummary> items, IReadOnlyList<WorkItemPerson> people, CancellationToken cancellationToken)
    {
        var byUser = (people ?? [])
            .Where(person => !string.IsNullOrEmpty(person.UserId) && !string.IsNullOrEmpty(person.StaffMemberId))
            .GroupBy(person => person.UserId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().StaffMemberId, StringComparer.Ordinal);
        var unknown = items
            .SelectMany(item => item.Assignees)
            .Where(person => string.IsNullOrEmpty(person.StaffMemberId) && !string.IsNullOrEmpty(person.UserId) && !byUser.ContainsKey(person.UserId))
            .Select(person => person.UserId)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (unknown.Count > 0)
        {
            foreach (var staffMember in await _staff.GetByUserIdsAsync(unknown, cancellationToken))
            {
                byUser.TryAdd(staffMember.UserId, staffMember.ItemId);
            }
        }

        foreach (var item in items)
        {
            if (!item.CanView)
            {
                item.Mask();
            }

            if (item.Assignees.Any(person => string.IsNullOrEmpty(person.StaffMemberId)))
            {
                item.Assignees = [.. item.Assignees.Select(person => !string.IsNullOrEmpty(person.StaffMemberId) || string.IsNullOrEmpty(person.UserId)
                    ? person
                    : person with { StaffMemberId = byUser.GetValueOrDefault(person.UserId) })];
            }
        }
    }
}
