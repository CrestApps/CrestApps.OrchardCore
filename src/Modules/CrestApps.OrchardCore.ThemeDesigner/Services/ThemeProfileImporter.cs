using CrestApps.Core;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Creates and updates profiles from a recipe. Whoever may run a recipe may do so, but what it brings passes the same
/// checks as what a designer saves.
/// </summary>
internal sealed class ThemeProfileImporter
{
    private readonly ThemeProfileStore _store;
    private readonly ThemeProfileEditor _editor;
    private readonly ThemeProfilePublisher _publisher;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public ThemeProfileImporter(
        ThemeProfileStore store,
        ThemeProfileEditor editor,
        ThemeProfilePublisher publisher,
        IClock clock,
        IStringLocalizer<ThemeProfileImporter> stringLocalizer)
    {
        _store = store;
        _editor = editor;
        _publisher = publisher;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Creates the profile, or replaces the items of the one with the same identifier or name.
    /// </summary>
    /// <param name="imported">The profile, with its items.</param>
    /// <param name="publish">Whether the site shows it from now on.</param>
    public async Task<ThemeDesignResult> ImportAsync(ThemeProfile imported, bool publish)
    {
        ArgumentNullException.ThrowIfNull(imported);

        var name = imported.Name?.Trim();

        if (string.IsNullOrEmpty(name) || name.Length > ThemeProfileManager.MaxNameLength)
        {
            return ThemeDesignResult.Failed(S["Every profile needs a name of up to {0} characters.", ThemeProfileManager.MaxNameLength]);
        }

        // The addresses of the pages, and the columns of the database, only have room for the identifiers this module makes.
        if (imported.Items
            .Select(item => item.ItemId)
            .Prepend(imported.ProfileId)
            .FirstOrDefault(id => !string.IsNullOrEmpty(id) && !UniqueId.IsValid(id)) is { } invalid)
        {
            return ThemeDesignResult.Failed(S["The profile '{0}' isn't imported: {1}", name, S["'{0}' can't be an identifier. Leave it out, or use one another site exported.", invalid]]);
        }

        var sameName = (await _store.ListAsync()).FirstOrDefault(profile => string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase));
        var profile = await _store.FindAsync(imported.ProfileId) ?? sameName;

        if (sameName is not null && sameName.ProfileId != profile.ProfileId)
        {
            return ThemeDesignResult.Failed(S["There is a profile named '{0}' already.", name]);
        }

        var isNew = profile is null;

        profile ??= new ThemeProfile
        {
            ProfileId = string.IsNullOrEmpty(imported.ProfileId) ? UniqueId.GenerateId() : imported.ProfileId,
            CreatedUtc = _clock.UtcNow,
            ModifiedUtc = _clock.UtcNow,
            Revision = UniqueId.GenerateId(),
        };

        // An item a recipe names without an identifier is the one the profile has by that name.
        var existing = new ThemeProfileContent(profile.Items);

        foreach (var item in imported.Items)
        {
            item.ItemId = string.IsNullOrEmpty(item.ItemId) ? existing.Find(item.Kind, item.Name)?.ItemId : item.ItemId;
        }

        if (imported.Items.Where(item => item.ItemId is not null).GroupBy(item => item.ItemId, StringComparer.Ordinal).Any(group => group.Skip(1).Any()))
        {
            return ThemeDesignResult.Failed(S["The profile '{0}' isn't imported: {1}", name, S["It has the same item twice."]]);
        }

        var oldName = profile.Name;

        profile.Name = name;
        profile.Description = string.IsNullOrWhiteSpace(imported.Description) ? null : imported.Description.Trim();

        var result = await _editor.ReplaceAllAsync(profile, imported.Items, ThemeProfileItemVersionSource.Imported, checkPermissions: false);

        if (!result.Succeeded)
        {
            profile.Name = oldName;

            return ThemeDesignResult.Failed(result.Errors.Select(error => S["The profile '{0}' isn't imported: {1}", name, error].Value));
        }

        profile.StarterDesign = imported.StarterDesign;

        // Its name and description may be all that changed, or all there is.
        await _store.SaveAsync(profile);

        if (!isNew && oldName != name && (await _store.GetPublishedAsync()).ProfileId == profile.ProfileId)
        {
            await _store.RenamePublishedAsync(name);
        }

        return publish ? await _publisher.PublishImportedAsync(profile) : ThemeDesignResult.Success(profile.ProfileId);
    }
}
