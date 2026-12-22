using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// Creates, suspends and resumes child tenants for automations such as workflows. Every operation can be repeated: it
/// makes sure of a state instead of making a change. It goes through <see cref="ChildTenantManager"/>, so the parent
/// policy, the limits and the activity log apply as they do to a person.
/// </summary>
public sealed class ChildTenantAutomationService
{
    private const int MaxNamesInError = 5;

    private readonly ChildTenantManager _manager;
    private readonly ChildTenantEntryStore _entryStore;
    private readonly HierarchyLabelsProvider _labelsProvider;
    private readonly ShellSettings _shellSettings;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantAutomationService"/> class.
    /// </summary>
    /// <param name="manager">The child tenant manager.</param>
    /// <param name="entryStore">The registry store.</param>
    /// <param name="labelsProvider">The labels provider.</param>
    /// <param name="shellSettings">The settings of the parent tenant.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChildTenantAutomationService(
        ChildTenantManager manager,
        ChildTenantEntryStore entryStore,
        HierarchyLabelsProvider labelsProvider,
        ShellSettings shellSettings,
        IStringLocalizer<ChildTenantAutomationService> stringLocalizer)
    {
        _manager = manager;
        _entryStore = entryStore;
        _labelsProvider = labelsProvider;
        _shellSettings = shellSettings;
        S = stringLocalizer;
    }

    /// <summary>
    /// Makes sure the child tenant of a request exists and is set up.
    /// </summary>
    /// <param name="request">The creation request, with a creation key.</param>
    /// <param name="actor">The automation.</param>
    public Task<EnsureChildTenantResult> CreateAsync(CreateChildTenantRequest request, HierarchyActor actor)
        => _manager.RunAsAsync(actor, () => _manager.EnsureCreatedAsync(request));

    /// <summary>
    /// Makes sure child tenants are suspended.
    /// </summary>
    /// <param name="target">The child tenants.</param>
    /// <param name="actor">The automation.</param>
    public Task<ChildTenantChanges> SuspendAsync(ChildTenantTarget target, HierarchyActor actor)
        => ChangeAsync(target, actor, _manager.EnsureSuspendedAsync);

    /// <summary>
    /// Makes sure child tenants are running.
    /// </summary>
    /// <param name="target">The child tenants.</param>
    /// <param name="actor">The automation.</param>
    public Task<ChildTenantChanges> ResumeAsync(ChildTenantTarget target, HierarchyActor actor)
        => ChangeAsync(target, actor, _manager.EnsureResumedAsync);

    private async Task<ChildTenantChanges> ChangeAsync(
        ChildTenantTarget target,
        HierarchyActor actor,
        Func<string, Task<(TenantHierarchyResult Result, bool Changed)>> change)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (!_shellSettings.IsParentTenant())
        {
            return Failed(S["This tenant is not a parent tenant."]);
        }

        var (error, entries) = string.IsNullOrWhiteSpace(target.Name)
            ? await FindByOwnerAsync(target)
            : await FindByNameAsync(target);

        if (error is not null)
        {
            return Failed(error);
        }

        var items = new List<ChildTenantChange>();

        foreach (var entry in entries)
        {
            var (result, changed) = await _manager.RunAsAsync(actor, () => change(entry.EntryId));

            items.Add(new ChildTenantChange(entry, result, changed));
        }

        return new ChildTenantChanges(null, items);
    }

    private async Task<(string Error, IReadOnlyList<ChildTenantEntry> Entries)> FindByNameAsync(ChildTenantTarget target)
    {
        var name = target.Name.Trim();

        ChildTenantEntry[] found =
        [
            await _entryStore.FindByEntryIdAsync(name),
            await _entryStore.FindByTenantNameAsync(name),
            await _entryStore.FindBySlugAsync(name.ToLowerInvariant()),
        ];

        // The address of one child tenant could read like the identifier of another. Neither is guessed at.
        var entries = found.Where(entry => entry is not null).DistinctBy(entry => entry.EntryId).ToList();

        if (entries.Count == 0)
        {
            return (S["No {0} has the name or address '{1}'.", _labelsProvider.GetLabels().ChildLower, name], null);
        }

        if (entries.Count > 1)
        {
            return (S["'{0}' names more than one {1}. Use its tenant name.", name, _labelsProvider.GetLabels().ChildLower], null);
        }

        if (!target.Owner.IsEmpty && entries.First().Owner != target.Owner)
        {
            return (S["The {0} '{1}' does not belong to '{2}'.", _labelsProvider.GetLabels().ChildLower, name, target.Owner], null);
        }

        return (null, entries);
    }

    private async Task<(string Error, IReadOnlyList<ChildTenantEntry> Entries)> FindByOwnerAsync(ChildTenantTarget target)
    {
        if (target.Owner.IsEmpty)
        {
            return (S["Name the {0} or its owner.", _labelsProvider.GetLabels().ChildLower], null);
        }

        var entries = await _entryStore.ListByOwnerAsync(target.Owner);

        if (entries.Count == 0)
        {
            return (S["No {0} belongs to '{1}'.", _labelsProvider.GetLabels().ChildLower, target.Owner], null);
        }

        if (entries.Count > 1 && !target.AllOfOwner)
        {
            return (S["{0} {1} belong to '{2}', so none was changed: {3}. Name one of them, or choose to change all of them.",
                entries.Count,
                _labelsProvider.GetLabels().ChildrenLower,
                target.Owner,
                string.Join(", ", entries.Take(MaxNamesInError).Select(entry => entry.Slug))], null);
        }

        return (null, entries);
    }

    private static ChildTenantChanges Failed(string error)
        => new(error, []);
}
