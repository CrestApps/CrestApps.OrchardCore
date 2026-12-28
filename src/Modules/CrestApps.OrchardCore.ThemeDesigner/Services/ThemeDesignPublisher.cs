using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Publishes the signed-in user's theme draft, whole or some changes of it.
/// </summary>
internal sealed class ThemeDesignPublisher : IThemeDesignPublisher
{
    private readonly ThemeDesignAccess _access;
    private readonly ThemeDesignDraftStore _draftStore;
    private readonly ThemeDesignLiveItems _liveItems;
    private readonly ThemeDesignChecks _checks;
    private readonly ThemeDesignHistoryStore _historyStore;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public ThemeDesignPublisher(
        ThemeDesignAccess access,
        ThemeDesignDraftStore draftStore,
        ThemeDesignLiveItems liveItems,
        ThemeDesignChecks checks,
        ThemeDesignHistoryStore historyStore,
        IClock clock,
        IStringLocalizer<ThemeDesignPublisher> stringLocalizer)
    {
        _access = access;
        _draftStore = draftStore;
        _liveItems = liveItems;
        _checks = checks;
        _historyStore = historyStore;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<ThemeDesignPublishPlan> GetPlanAsync(IReadOnlyCollection<string> keys = null)
        => (await PlanAsync(keys, await _draftStore.GetAsync(_access.UserId))).Plan;

    /// <inheritdoc />
    public async Task<ThemeDesignResult> PublishAsync()
    {
        var draft = await _draftStore.LoadAsync(_access.UserId);
        var work = await PlanAsync(keys: null, draft);

        if (work.Plan.CanPublish && work.Plan.HasConflicts)
        {
            return ThemeDesignResult.Failed(work.Plan.Items
                .Where(item => item.HasConflict)
                .Select(item => S["'{0}' was changed on the site after you started your draft change, so publishing would overwrite that newer version. Review it under Design > Appearance customizations and publish it there.", item.Change.Name].Value));
        }

        return await PublishAsync(draft, work);
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> PublishAsync(IReadOnlyCollection<string> keys, string token)
    {
        var draft = await _draftStore.LoadAsync(_access.UserId);
        var work = await PlanAsync(keys, draft);

        if (work.Plan.CanPublish && !string.Equals(work.Plan.Token, token, StringComparison.Ordinal))
        {
            return ThemeDesignResult.Failed(S["Your draft or the site changed since you reviewed this. Check it again before you publish."]);
        }

        return await PublishAsync(draft, work);
    }

    private async Task<ThemeDesignResult> PublishAsync(ThemeDesignDraft draft, PublishWork work)
    {
        if (!work.Plan.CanPublish)
        {
            return ThemeDesignResult.Failed(work.Plan.Errors);
        }

        // Everything was checked before anything is applied, and it is all stored in one transaction.
        foreach (var change in work.Changes)
        {
            await _historyStore.RecordAsync(work.Live.Get(change.Kind, change.Name), change, ThemeDesignVersionSource.Published);
        }

        await _liveItems.ApplyAsync(work.Changes);

        var published = work.Changes.Select(change => change.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        draft.Templates.RemoveAll(change => published.Contains(ThemeDesignChange.GetKey(ThemeDesignChange.GetKind(change.Scope), change.Name)));
        draft.Resources.RemoveAll(change => published.Contains(ThemeDesignChange.GetKey(ThemeDesignChangeKind.SiteResource, change.Name)));
        draft.ModifiedUtc = _clock.UtcNow;

        // Saving a draft with no change left deletes it.
        await _draftStore.SaveAsync(draft);

        return ThemeDesignResult.Success();
    }

    private async Task<PublishWork> PlanAsync(IReadOnlyCollection<string> keys, ThemeDesignDraft draft)
    {
        var live = await _liveItems.GetAsync();

        if (draft is null || draft.ChangeCount == 0)
        {
            return new PublishWork(Refused([S["Your draft has no change to publish."]]), live, []);
        }

        var changes = GetDraftChanges(draft);
        var wanted = keys?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selected = changes.Where(change => wanted is null || wanted.Contains(change.Snapshot.Key)).ToList();

        if (selected.Count == 0)
        {
            return new PublishWork(Refused([S["Your draft no longer has this change."]]), live, []);
        }

        var reasons = AddRequiredChanges(live, changes, selected);
        var snapshots = selected.Select(change => change.Snapshot).ToArray();
        var after = live.With(snapshots);
        var errors = new List<string>();

        foreach (var kind in snapshots.Select(change => change.Kind).Distinct())
        {
            if (await _access.GetRefusalAsync(kind) is { } refusal)
            {
                errors.Add(refusal);
            }
        }

        // The other resources are taken as they will be, so two that trade a dependency can be published together.
        foreach (var change in snapshots.Where(change => change.Resource is not null))
        {
            errors.AddRange((await _checks.CheckResourceAsync(change.Resource, after)).Select(error => $"{change.Name}: {error}"));
        }

        errors.AddRange(_checks.GetBrokenTemplates(live, snapshots).Select(_checks.Describe));

        var plan = new ThemeDesignPublishPlan
        {
            Items = selected
                .OrderBy(change => reasons.ContainsKey(change.Snapshot.Key))
                .ThenBy(change => change.Snapshot.Kind)
                .ThenBy(change => change.Snapshot.Name, StringComparer.OrdinalIgnoreCase)
                .Select(change => new ThemeDesignPublishPlanItem
                {
                    Change = ToChange(change, live),
                    RequiredBecause = reasons.GetValueOrDefault(change.Snapshot.Key),
                    HasConflict = HasConflict(change, live),
                })
                .ToArray(),
            Errors = errors.Distinct(StringComparer.Ordinal).ToArray(),
            Token = GetToken(snapshots, live),
        };

        return new PublishWork(plan, live, snapshots);
    }

    // Adds the draft's changes the selected ones can't go live without, and returns why each was added. A template that
    // would ask for something nothing defines needs the draft's resource of that name, or else its own change that stops
    // asking for it. Added changes can need others, so it repeats until nothing is missing.
    private Dictionary<string, string> AddRequiredChanges(ThemeDesignItemSet live, IReadOnlyList<DraftChange> changes, List<DraftChange> selected)
    {
        var reasons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        while (true)
        {
            var snapshots = selected.Select(change => change.Snapshot).ToArray();
            var added = false;

            foreach (var broken in _checks.GetBrokenTemplates(live, snapshots))
            {
                var resource = FindUnselected(ThemeDesignChangeKind.SiteResource, broken.Tag.Name);

                if (resource?.Snapshot.Resource is not null && _checks.IsDefined(broken.Tag, new ThemeDesignItemSet([resource.Snapshot])))
                {
                    Add(resource, S["The template '{0}' asks for it by name.", broken.Template.Name]);

                    continue;
                }

                var template = FindUnselected(broken.Template.Kind, broken.Template.Name);

                if (template is not null && !ThemeResourceTags.GetLiquid(template.Snapshot.Content).Any(tag => tag.Source is null && tag.IsSameResource(broken.Tag)))
                {
                    Add(template, S["The live version asks for '{0}' by name, which would no longer be there.", broken.Tag.Name]);
                }
            }

            // A resource that must come after another one of the draft goes live together with it, or it would load alone.
            var after = live.With(selected.Select(change => change.Snapshot));

            foreach (var (name, dependency, isScript) in selected.ToArray()
                .Where(change => change.Snapshot.Resource is not null)
                .SelectMany(change => (change.Snapshot.Resource.Dependencies ?? []).Select(dependency => (change.Snapshot.Name, dependency.Split(':')[0].Trim(), change.Snapshot.Resource.Type == SiteResources.Models.SiteResourceType.Script))))
            {
                var tag = new ThemeResourceTag(dependency, isScript, Source: null, Version: null);

                if (FindUnselected(ThemeDesignChangeKind.SiteResource, dependency) is { Snapshot.Resource: not null } resource &&
                    !_checks.IsDefined(tag, after) &&
                    _checks.IsDefined(tag, new ThemeDesignItemSet([resource.Snapshot])))
                {
                    Add(resource, S["'{0}' depends on it.", name]);
                }
            }

            if (!added)
            {
                return reasons;
            }

            void Add(DraftChange change, string reason)
            {
                selected.Add(change);
                reasons[change.Snapshot.Key] = reason;
                added = true;
            }
        }

        DraftChange FindUnselected(ThemeDesignChangeKind kind, string name)
        {
            var key = ThemeDesignChange.GetKey(kind, name);

            return selected.Any(change => string.Equals(change.Snapshot.Key, key, StringComparison.OrdinalIgnoreCase))
                ? null
                : changes.FirstOrDefault(change => string.Equals(change.Snapshot.Key, key, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Gets whether publishing a change would overwrite a version that went live after the change was started.
    /// </summary>
    internal static bool HasConflict(string baseFingerprint, ThemeDesignSnapshot draft, ThemeDesignSnapshot live)
        => baseFingerprint is not null && live.Fingerprint != baseFingerprint && live.Fingerprint != draft.Fingerprint;

    private static bool HasConflict(DraftChange change, ThemeDesignItemSet live)
        => HasConflict(change.BaseFingerprint, change.Snapshot, live.Get(change.Snapshot.Kind, change.Snapshot.Name));

    private static ThemeDesignChange ToChange(DraftChange change, ThemeDesignItemSet live)
        => new()
        {
            Kind = change.Snapshot.Kind,
            Name = change.Snapshot.Name,
            ModifiedUtc = change.ModifiedUtc,
            Status = change.Snapshot.Removed
                ? ThemeDesignChangeStatus.Removed
                : live.Get(change.Snapshot.Kind, change.Snapshot.Name).Removed ? ThemeDesignChangeStatus.Added : ThemeDesignChangeStatus.Changed,
        };

    private static DraftChange[] GetDraftChanges(ThemeDesignDraft draft)
        =>
        [
            .. draft.Templates.Select(change => new DraftChange(ThemeDesignSnapshot.From(change), change.BaseFingerprint, change.ModifiedUtc)),
            .. draft.Resources.Select(change => new DraftChange(ThemeDesignSnapshot.From(change), change.BaseFingerprint, change.ModifiedUtc)),
        ];

    private static string GetToken(IEnumerable<ThemeDesignSnapshot> changes, ThemeDesignItemSet live)
    {
        var parts = changes
            .OrderBy(change => change.Key, StringComparer.OrdinalIgnoreCase)
            .Select(change => $"{change.Key.ToUpperInvariant()}|{change.Fingerprint}|{live.Get(change.Kind, change.Name).Fingerprint}");

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', parts))));
    }

    private static ThemeDesignPublishPlan Refused(IReadOnlyList<string> errors)
        => new() { Errors = errors };

    private sealed record DraftChange(ThemeDesignSnapshot Snapshot, string BaseFingerprint, DateTime ModifiedUtc);

    private sealed record PublishWork(ThemeDesignPublishPlan Plan, ThemeDesignItemSet Live, ThemeDesignSnapshot[] Changes);
}
