using System.Security.Claims;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// The names a page of allocations shows, read once per request for every row: people's names, work roles' names (when
/// Rates is on) and the work items as the viewer may see them, masked through each work item source.
/// </summary>
public sealed class ResourcePlanningLabels
{
    private readonly IStaffDirectory _staff;
    private readonly IWorkItemDirectory _workItems;
    private readonly IServiceProvider _services;
    private readonly Dictionary<string, string> _people = new(StringComparer.Ordinal);
    private readonly Dictionary<RecordRef, WorkItemSummary> _items = [];
    private Dictionary<string, string> _roles;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResourcePlanningLabels"/> class.
    /// </summary>
    public ResourcePlanningLabels(IStaffDirectory staff, IWorkItemDirectory workItems, IServiceProvider services)
    {
        _staff = staff;
        _workItems = workItems;
        _services = services;
    }

    /// <summary>
    /// Reads the names of the allocations of a page at once.
    /// </summary>
    public async Task LoadAsync(IEnumerable<Allocation> allocations, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        var list = allocations?.ToList() ?? [];
        var people = list.Select(allocation => allocation.StaffMemberId).Where(id => !string.IsNullOrEmpty(id) && !_people.ContainsKey(id)).Distinct(StringComparer.Ordinal).ToList();

        if (people.Count > 0)
        {
            foreach (var (id, name) in await _staff.GetNamesAsync(people, cancellationToken))
            {
                _people[id] = name;
            }
        }

        var items = list.Select(allocation => allocation.WorkItem).Where(item => !item.IsEmpty && !_items.ContainsKey(item)).Distinct().ToList();

        if (items.Count > 0)
        {
            foreach (var (item, summary) in await _workItems.GetAsync(items, viewer, cancellationToken))
            {
                _items[item] = summary;
            }
        }
    }

    /// <summary>
    /// Gets a person's name, or their id when it isn't known.
    /// </summary>
    public string PersonName(string staffMemberId)
        => string.IsNullOrEmpty(staffMemberId) ? null : _people.GetValueOrDefault(staffMemberId, staffMemberId);

    /// <summary>
    /// Gets a piece of work as the viewer may see it, or <see langword="null"/>.
    /// </summary>
    public WorkItemSummary WorkItem(RecordRef item)
        => item.IsEmpty ? null : _items.GetValueOrDefault(item);

    /// <summary>
    /// Gets the names of the work roles, by id; empty when Rates is off.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>> RolesAsync(CancellationToken cancellationToken = default)
    {
        if (_roles is null)
        {
            _roles = new Dictionary<string, string>(StringComparer.Ordinal);

            if (_services.GetService<IWorkRoleManager>() is { } roles)
            {
                foreach (var role in await roles.GetAllAsync(cancellationToken))
                {
                    _roles[role.ItemId] = role.Name;
                }
            }
        }

        return _roles;
    }

    /// <summary>
    /// Gets a work role's name, or its id when it isn't known.
    /// </summary>
    public async Task<string> RoleNameAsync(string workRoleId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(workRoleId) ? null : (await RolesAsync(cancellationToken)).GetValueOrDefault(workRoleId, workRoleId);
}

/// <summary>
/// What the allocation editor asks besides the allocation itself, for the controller that books it.
/// </summary>
public sealed class AllocationEditorState
{
    /// <summary>
    /// Gets or sets whether the work is given to the person too.
    /// </summary>
    public bool AssignWorkItem { get; set; }
}
