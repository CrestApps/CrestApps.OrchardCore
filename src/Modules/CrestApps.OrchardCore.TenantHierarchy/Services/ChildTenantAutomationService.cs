using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// Creates, suspends, resumes and removes child tenants for automations such as workflows and other modules. Every operation can be repeated: it
/// makes sure of a state instead of making a change. It goes through <see cref="ChildTenantManager"/>, so the parent
/// policy, the limits and the activity log apply as they do to a person.
/// </summary>
public sealed class ChildTenantAutomationService : IChildTenantProvisioner
{
    private const int MaxNamesInError = 5;

    private readonly ChildTenantManager _manager;
    private readonly ChildTenantAdministratorService _administrators;
    private readonly ITenantHierarchyBroker _broker;
    private readonly ChildTenantEntryStore _entryStore;
    private readonly HierarchyLabelsProvider _labelsProvider;
    private readonly ShellSettings _shellSettings;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantAutomationService"/> class.
    /// </summary>
    /// <param name="manager">The child tenant manager.</param>
    /// <param name="administrators">Invites the first administrator of a child tenant.</param>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="entryStore">The registry store.</param>
    /// <param name="labelsProvider">The labels provider.</param>
    /// <param name="shellSettings">The settings of the parent tenant.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChildTenantAutomationService(
        ChildTenantManager manager,
        ChildTenantAdministratorService administrators,
        ITenantHierarchyBroker broker,
        ChildTenantEntryStore entryStore,
        HierarchyLabelsProvider labelsProvider,
        ShellSettings shellSettings,
        IStringLocalizer<ChildTenantAutomationService> stringLocalizer)
    {
        _manager = manager;
        _administrators = administrators;
        _broker = broker;
        _entryStore = entryStore;
        _labelsProvider = labelsProvider;
        _shellSettings = shellSettings;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetRecipeNamesAsync(CancellationToken cancellationToken = default)
        => [.. (await _manager.GetAllowedRecipesAsync()).Select(recipe => recipe.Name)];

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TenantFeatureProfile>> GetFeatureProfilesAsync(CancellationToken cancellationToken = default)
        => _shellSettings.IsParentTenant() ? await _broker.GetFeatureProfilesAsync(cancellationToken) : [];

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ChildTenantUsage>> GetUsageAsync(string entryId, IReadOnlyCollection<KeyValuePair<string, long>> amounts = null, CancellationToken cancellationToken = default)
        => _shellSettings.IsParentTenant() && !string.IsNullOrEmpty(entryId) ? await _broker.GetChildUsageAsync(entryId, amounts, cancellationToken) : [];

    /// <inheritdoc/>
    public async Task<ChildTenantRequestCheck> CheckAsync(CreateChildTenantRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new Dictionary<string, string>(await _manager.ValidateCreateAsync(request), StringComparer.Ordinal);

        // Creating it says so too, but a buyer must hear it before they pay.
        if (_shellSettings.IsParentTenant() && await _entryStore.CountAsync() is var count && _shellSettings.GetParentPolicy().MaxChildren is var maximum && count >= maximum)
        {
            errors[nameof(ParentTenantPolicy.MaxChildren)] = S["You have reached the limit of {0} {1}.", maximum, _labelsProvider.GetLabels().ChildrenLower];
        }

        return new ChildTenantRequestCheck(errors, _manager.GetAddress(request.Slug));
    }

    /// <inheritdoc/>
    public Task<EnsureChildTenantResult> EnsureCreatedAsync(CreateChildTenantRequest request, HierarchyActor actor, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return _manager.RunAsAsync(actor, () => _manager.EnsureCreatedAsync(request));
    }

    /// <inheritdoc/>
    public Task<ChildTenantChanges> EnsureSuspendedAsync(ChildTenantTarget target, HierarchyActor actor, string reason = null, CancellationToken cancellationToken = default)
        => ChangeAsync(target, actor, entryId => _manager.EnsureSuspendedAsync(entryId, reason), GetSuspendObstacle, cancellationToken);

    /// <inheritdoc/>
    public Task<ChildTenantChanges> EnsureResumedAsync(ChildTenantTarget target, HierarchyActor actor, bool includeSuspendedByPerson = false, CancellationToken cancellationToken = default)
        => ChangeAsync(
            target,
            actor,
            entryId => _manager.EnsureResumedAsync(entryId, includeSuspendedByPerson),
            info => info.CanEnter
                ? Obstacle.InWantedState
                : info.IsSetupUnfinished
                ? default
                : Obstacle.From(_manager.GetResumeRefusal(info, includeSuspendedByPerson)),
            cancellationToken);

    /// <inheritdoc/>
    public async Task<ChildTenantChanges> EnsureRemovedAsync(ChildTenantTarget target, HierarchyActor actor, string reason = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        // One that is gone is in the wanted state. One that exists and belongs to another record is a mistake.
        return _shellSettings.IsParentTenant() && !await ExistsAsync(target)
            ? new ChildTenantChanges(null, [], [])
            : await ChangeAsync(target, actor, entryId => _manager.EnsureRemovedAsync(entryId, reason), GetRemoveObstacle, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<ChildTenantChanges> EnsurePlanAsync(ChildTenantTarget target, ChildTenantPlan plan, HierarchyActor actor, CancellationToken cancellationToken = default)
        => ChangeAsync(
            target,
            actor,
            entryId => _manager.SetPlanAsync(entryId, plan, keepsExceptions: true),
            info => info.Entry.Status is ChildTenantStatus.Ready or ChildTenantStatus.Provisioning && info.State != ChildTenantRuntimeState.ChangedByPlatform
                ? default
                : Obstacle.From(TenantHierarchyResult.Failure(S["The {0} is not ready, so its plan was not changed.", _labelsProvider.GetLabels().ChildLower])),
            cancellationToken);

    /// <inheritdoc/>
    public Task<TenantHierarchyResult> EnsureAdministratorInvitedAsync(string entryId, ChildAdministratorRequest administrator, HierarchyActor actor, CancellationToken cancellationToken = default)
        => _manager.RunAsAsync(actor, () => _administrators.InviteAsync(entryId, administrator, again: false, cancellationToken));

    /// <inheritdoc/>
    public async Task<ChildTenantInfo> FindByCreationKeyAsync(string creationKey, CancellationToken cancellationToken = default)
        => _shellSettings.IsParentTenant() && !string.IsNullOrEmpty(creationKey) && await _entryStore.FindByCreationKeyAsync(creationKey) is { } entry
            ? await _broker.GetChildAsync(entry.EntryId)
            : null;

    /// <inheritdoc/>
    public async Task<ChildTenantInfo> FindByTenantNameAsync(string tenantName, CancellationToken cancellationToken = default)
        => _shellSettings.IsParentTenant() && !string.IsNullOrEmpty(tenantName) && await _entryStore.FindByTenantNameAsync(tenantName) is { } entry
            ? await _broker.GetChildAsync(entry.EntryId)
            : null;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ChildTenantInfo>> FindByOwnerAsync(RecordRef owner, CancellationToken cancellationToken = default)
    {
        if (!_shellSettings.IsParentTenant())
        {
            return [];
        }

        var children = new List<ChildTenantInfo>();

        foreach (var entry in await _entryStore.ListByOwnerAsync(owner))
        {
            if (await _broker.GetChildAsync(entry.EntryId) is { } info)
            {
                children.Add(info);
            }
        }

        return children;
    }

    private async Task<ChildTenantChanges> ChangeAsync(
        ChildTenantTarget target,
        HierarchyActor actor,
        Func<string, Task<ChildTenantStateChange>> change,
        Func<ChildTenantInfo, Obstacle> getObstacle,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (!_shellSettings.IsParentTenant())
        {
            return Refused(TenantHierarchyResult.Failure(S["This tenant is not a parent tenant."]));
        }

        IReadOnlyList<ChildTenantChange> skipped = [];
        string error;
        IReadOnlyList<ChildTenantEntry> entries;

        if (string.IsNullOrWhiteSpace(target.Name))
        {
            (error, entries) = await FindByOwnerAsync(target);

            if (error is null)
            {
                (var refusal, entries, skipped) = await SelectAsync(target, entries, getObstacle);

                if (refusal is not null)
                {
                    return new ChildTenantChanges(refusal, [], skipped);
                }
            }
        }
        else
        {
            (error, entries) = await FindByNameAsync(target);
        }

        if (error is not null)
        {
            return Refused(TenantHierarchyResult.Failure(error));
        }

        var items = new List<ChildTenantChange>();

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The state is read again once the child tenant is locked, so what was selected above decides nothing.
            var (result, changed, suspension, featuresOutsidePlan) = await _manager.RunAsAsync(actor, () => change(entry.EntryId));

            items.Add(new ChildTenantChange(entry, result, changed, suspension, featuresOutsidePlan));
        }

        return new ChildTenantChanges(null, items, skipped);
    }

    // Sorts the child tenants of an owner. Only those that can change make it unclear which one is meant, so a leftover of a
    // failed setup or one that is being removed does not stand in the way of the one that is in use.
    private async Task<(TenantHierarchyResult Refusal, IReadOnlyList<ChildTenantEntry> Entries, IReadOnlyList<ChildTenantChange> Skipped)> SelectAsync(
        ChildTenantTarget target,
        IReadOnlyList<ChildTenantEntry> entries,
        Func<ChildTenantInfo, Obstacle> getObstacle)
    {
        var changeable = new List<ChildTenantEntry>();
        var unchanged = new List<ChildTenantEntry>();
        var skipped = new List<ChildTenantChange>();
        var isWanted = true;

        foreach (var entry in entries)
        {
            var info = await _broker.RefreshChildAsync(entry.EntryId);

            if (info is null)
            {
                continue;
            }

            var obstacle = getObstacle(info);

            if (obstacle.Reason is not null)
            {
                skipped.Add(new ChildTenantChange(entry, obstacle.Reason, false, info.Suspension));
                isWanted &= obstacle.IsInWantedState;
            }
            else if (obstacle.IsInWantedState)
            {
                unchanged.Add(entry);
            }
            else
            {
                changeable.Add(entry);
            }
        }

        if (changeable.Count > 1 && !target.AllOfOwner)
        {
            return (TenantHierarchyResult.Failure(S["{0} {1} belong to '{2}', so none was changed: {3}. Name one of them, or choose to change all of them.",
                changeable.Count,
                _labelsProvider.GetLabels().ChildrenLower,
                target.Owner,
                string.Join(", ", changeable.Take(MaxNamesInError).Select(entry => entry.Slug))]), [], skipped);
        }

        if (changeable.Count == 0 && unchanged.Count == 0 && !isWanted)
        {
            var reasons = string.Join(' ', skipped.Select(item => $"{item.Entry.DisplayName}: {item.Result.Error}"));

            return (skipped.All(item => item.Result.IsBusy) ? TenantHierarchyResult.Busy(reasons) : TenantHierarchyResult.Failure(reasons), [], skipped);
        }

        return (null, [.. changeable, .. unchanged], skipped);
    }

    // A child tenant that is being set up will run, so it can change: the task ends as busy and is retried.
    private Obstacle GetSuspendObstacle(ChildTenantInfo info)
    {
        var child = _labelsProvider.GetLabels().ChildLower;

        if (ChildTenantManager.IsOffline(info))
        {
            return new Obstacle(true, info.Entry.Status switch
            {
                ChildTenantStatus.Failed => TenantHierarchyResult.Failure(S["The setup of the {0} failed.", child]),
                ChildTenantStatus.Removing or ChildTenantStatus.PendingRemoval => TenantHierarchyResult.Failure(S["The {0} is being removed.", child]),
                _ => null,
            });
        }

        if (info.Entry.Status == ChildTenantStatus.Removing)
        {
            // One whose removal began and that is still online is not skipped: the change is tried, so the automation is told
            // that it could not be suspended. It does not make unclear which other child tenant is meant.
            return info.State == ChildTenantRuntimeState.ChangedByPlatform
                ? new Obstacle(false, TenantHierarchyResult.Failure(S["The {0} is being removed.", child]))
                : Obstacle.InWantedState;
        }

        return info.State == ChildTenantRuntimeState.ChangedByPlatform && !string.IsNullOrEmpty(info.Entry.TenantId)
            ? Obstacle.From(_manager.GetResumeRefusal(info, includeSuspendedByPerson: true))
            : default;
    }

    // Several child tenants of one owner make it unclear which one is removed, unless they can't be: one that waits for its
    // removal already, or that the platform took away.
    private Obstacle GetRemoveObstacle(ChildTenantInfo info)
    {
        if (info.Entry.Status == ChildTenantStatus.PendingRemoval && info.State != ChildTenantRuntimeState.Running)
        {
            return Obstacle.InWantedState;
        }

        return info.State == ChildTenantRuntimeState.ChangedByPlatform &&
            info.Entry.Status != ChildTenantStatus.Removing &&
            !string.IsNullOrEmpty(info.Entry.TenantId)
                ? Obstacle.From(_manager.GetResumeRefusal(info, includeSuspendedByPerson: true))
                : default;
    }

    private async Task<bool> ExistsAsync(ChildTenantTarget target)
        => string.IsNullOrWhiteSpace(target.Name)
            ? target.Owner.IsEmpty || (await _entryStore.ListByOwnerAsync(target.Owner)).Count > 0
            : (await FindNamedAsync(target.Name.Trim())).Count > 0;

    // The address of one child tenant could read like the identifier of another. Neither is guessed at.
    private async Task<List<ChildTenantEntry>> FindNamedAsync(string name)
    {
        ChildTenantEntry[] found =
        [
            await _entryStore.FindByEntryIdAsync(name),
            await _entryStore.FindByTenantNameAsync(name),
            await _entryStore.FindBySlugAsync(name.ToLowerInvariant()),
        ];

        return [.. found.Where(entry => entry is not null).DistinctBy(entry => entry.EntryId)];
    }

    private async Task<(string Error, IReadOnlyList<ChildTenantEntry> Entries)> FindByNameAsync(ChildTenantTarget target)
    {
        var name = target.Name.Trim();
        var entries = await FindNamedAsync(name);

        if (entries.Count == 0)
        {
            return (S["No {0} has the name or address '{1}'.", _labelsProvider.GetLabels().ChildLower, name], null);
        }

        if (entries.Count > 1)
        {
            return (S["'{0}' names more than one {1}. Use its tenant name.", name, _labelsProvider.GetLabels().ChildLower], null);
        }

        if (!target.Owner.IsEmpty && !OwnerReference.AreSame(entries.First().Owner, target.Owner))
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

        return (null, entries);
    }

    private static ChildTenantChanges Refused(TenantHierarchyResult refusal)
        => new(refusal, [], []);

    /// <summary>
    /// Whether a child tenant is as the automation wants it, and why it cannot be changed. The default value is a child
    /// tenant that can be changed.
    /// </summary>
    private readonly record struct Obstacle(bool IsInWantedState, TenantHierarchyResult Reason)
    {
        public static Obstacle InWantedState => new(true, null);

        public static Obstacle From(TenantHierarchyResult refusal)
            => new(false, refusal);
    }
}
