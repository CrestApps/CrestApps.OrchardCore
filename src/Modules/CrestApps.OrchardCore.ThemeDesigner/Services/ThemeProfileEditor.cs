using CrestApps.Core;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Makes every change to the items of a profile, so each passes the same checks and is kept in the item's history,
/// whether it is an edit, a copy, a rollback or a restore.
/// </summary>
internal sealed class ThemeProfileEditor
{
    /// <summary>
    /// How many items a profile may hold.
    /// </summary>
    public const int MaxItems = 200;

    private readonly ThemeDesignAccess _access;
    private readonly ThemeProfileStore _store;
    private readonly IEnumerable<IThemeProfileItemHandler> _handlers;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public ThemeProfileEditor(
        ThemeDesignAccess access,
        ThemeProfileStore store,
        IEnumerable<IThemeProfileItemHandler> handlers,
        IClock clock,
        IStringLocalizer<ThemeProfileEditor> stringLocalizer)
    {
        _access = access;
        _store = store;
        _handlers = handlers;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Adds or replaces <paramref name="changed"/> in a profile and takes out <paramref name="removed"/>, all or nothing.
    /// </summary>
    /// <param name="profile">The stored profile. It is only changed when the change is made.</param>
    /// <param name="changed">The new state of items, by their identifier.</param>
    /// <param name="removed">The identifiers of items to take out.</param>
    /// <param name="source">How the items came to be like this.</param>
    /// <param name="checkPermissions">Whether the signed-in user makes the change, rather than a recipe.</param>
    public async Task<ThemeDesignResult> ApplyAsync(
        ThemeProfile profile,
        IReadOnlyCollection<ThemeProfileItem> changed,
        IReadOnlyCollection<string> removed,
        ThemeProfileItemVersionSource source,
        bool checkPermissions = true)
    {
        var before = new ThemeProfileContent(profile.Items);

        // Saving something as it is does nothing.
        var effective = changed
            .Select(Complete)
            .Where(item => before.FindById(item.ItemId)?.GetFingerprint() != item.GetFingerprint())
            .ToArray();
        var gone = before.Items.Where(item => removed.Contains(item.ItemId)).ToArray();
        var id = changed.FirstOrDefault()?.ItemId;

        if (effective.Length == 0 && gone.Length == 0)
        {
            return ThemeDesignResult.Success(id);
        }

        var replacedKinds = effective.Select(item => before.FindById(item.ItemId)?.Kind).OfType<string>();

        if (checkPermissions && await _access.GetRefusalsAsync(effective.Concat(gone).Select(item => item.Kind).Concat(replacedKinds)) is { Count: > 0 } refusals)
        {
            return ThemeDesignResult.Failed(refusals);
        }

        var byId = effective.ToDictionary(item => item.ItemId, StringComparer.Ordinal);
        var items = before.Items
            .Where(item => !removed.Contains(item.ItemId))
            .Select(item => byId.Remove(item.ItemId, out var replacement) ? replacement : item)
            .Concat(effective.Where(item => before.FindById(item.ItemId) is null))
            .ToList();

        if (items.Count > MaxItems && items.Count > profile.Items.Count)
        {
            return ThemeDesignResult.Failed(S["A profile can hold up to {0} items.", MaxItems]);
        }

        if (FindSharedName(items) is { } shared)
        {
            return ThemeDesignResult.Failed(ThemeProfileItemKinds.IsResource(shared.Kind)
                ? S["This profile has a stylesheet or script named '{0}' already. Edit that one, or choose another name.", shared.Name]
                : S["This profile has a '{0}' already. Edit that one, or choose another name.", shared.Name]);
        }

        var context = new ThemeProfileChangingContext(before, new ThemeProfileContent(items), effective)
        {
            ChecksPermissions = checkPermissions,
            Source = source,
        };

        foreach (var handler in _handlers)
        {
            await handler.ChangingAsync(context);
        }

        if (context.Errors.Count > 0)
        {
            return ThemeDesignResult.Failed(context.Errors.Distinct(StringComparer.Ordinal));
        }

        foreach (var item in effective)
        {
            var existing = before.FindById(item.ItemId);

            item.CreatedUtc = existing?.CreatedUtc ?? _clock.UtcNow;
            item.ModifiedUtc = _clock.UtcNow;
            item.ModifiedById = _access.UserId;
            item.ModifiedBy = _access.UserName;
            item.Revision = UniqueId.GenerateId();

            await _store.AddItemVersionAsync(profile.ProfileId, item, source);
        }

        profile.Items = items;
        profile.Revision = UniqueId.GenerateId();
        profile.ModifiedUtc = _clock.UtcNow;
        profile.ModifiedBy = _access.UserName;

        await _store.SaveAsync(profile);

        var state = await _store.GetStateAsync(_access.UserId);
        await _store.SetStateAsync(_access.UserId, profile.ProfileId, state?.PreviewProfileId);

        return ThemeDesignResult.Success(id);
    }

    /// <summary>
    /// Makes the items of a profile exactly <paramref name="items"/>.
    /// </summary>
    public Task<ThemeDesignResult> ReplaceAllAsync(ThemeProfile profile, IReadOnlyCollection<ThemeProfileItem> items, ThemeProfileItemVersionSource source, bool checkPermissions = true)
        => ApplyAsync(
            profile,
            items.Select(item => item.Clone()).ToArray(),
            profile.Items.Select(item => item.ItemId).Except(items.Select(item => item.ItemId)).ToArray(),
            source,
            checkPermissions);

    /// <summary>
    /// Puts an item back as it was in an earlier version. One that was added by its name after it was taken out makes place for it.
    /// </summary>
    /// <param name="profile">The stored profile.</param>
    /// <param name="item">The item as it was.</param>
    /// <param name="source">How the item came to be like this.</param>
    public Task<ThemeDesignResult> PutBackAsync(ThemeProfile profile, ThemeProfileItem item, ThemeProfileItemVersionSource source)
    {
        var replaced = _access.GetSource(item.Kind)?.HasUniqueNames == true && !profile.Items.Exists(other => other.ItemId == item.ItemId)
            ? new ThemeProfileContent(profile.Items).Find(item.Kind, item.Name)
            : null;

        return ApplyAsync(profile, [item.Clone()], replaced is null ? [] : [replaced.ItemId], source);
    }

    private static ThemeProfileItem Complete(ThemeProfileItem item)
    {
        // The settings of a stylesheet or script are the source of its name, and of which of the two it is.
        if (item.Resource is { } resource && !item.Hidden)
        {
            item.Name = resource.Name;
            item.Description = resource.Description;
            item.Kind = ThemeProfileItemKinds.GetResourceKind(resource.Type);
        }

        item.ItemId ??= UniqueId.GenerateId();
        item.Name = item.Name?.Trim();
        item.Description = string.IsNullOrWhiteSpace(item.Description) ? null : item.Description.Trim();

        // The checks tell stylesheets and scripts apart by their own identifier.
        if (item.Resource is { } named)
        {
            named.ItemId = item.ItemId;
            named.Name = item.Name;
        }

        return item;
    }

    private ThemeProfileItem FindSharedName(IEnumerable<ThemeProfileItem> items)
        => items
            .Where(item => _access.GetSource(item.Kind)?.HasUniqueNames == true && !string.IsNullOrEmpty(item.Name))
            .GroupBy(item => ThemeProfileContent.GetKey(item.Kind, item.Name), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Skip(1).Any())
            ?.Last();
}
