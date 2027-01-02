using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Extensions;
using OrchardCore.Templates.Models;
using OrchardCore.Templates.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Lists the template files through Orchard Core's assisted template services.
/// </summary>
internal sealed class ThemeFileTemplates : IThemeFileTemplates
{
    private const char Separator = ':';

    private readonly SourceTemplatesService _sourceTemplates;
    private readonly IExtensionManager _extensionManager;
    private readonly ThemeDesignAccess _access;
    private readonly ThemeProfileStore _store;

    internal readonly IStringLocalizer S;

    public ThemeFileTemplates(
        SourceTemplatesService sourceTemplates,
        IExtensionManager extensionManager,
        ThemeDesignAccess access,
        ThemeProfileStore store,
        IStringLocalizer<ThemeFileTemplates> stringLocalizer)
    {
        _sourceTemplates = sourceTemplates;
        _extensionManager = extensionManager;
        _access = access;
        _store = store;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeFileTemplatePlace>> ListPlacesAsync(ThemeDesignScope scope, CancellationToken cancellationToken = default)
    {
        if (!await CanReadAsync(scope))
        {
            return [];
        }

        var places = new List<ThemeFileTemplatePlace>();

        foreach (var source in _sourceTemplates.Sources)
        {
            var group = source.Name switch
            {
                ThemeTemplateSource.SourceName => S["Themes"].Value,
                FeatureTemplateSource.SourceName => S["Features"].Value,
                _ => source.DisplayName.Value,
            };

            places.AddRange((await source.GetScopesAsync(IsAdmin(scope))).Select(scope => new ThemeFileTemplatePlace
            {
                Value = $"{source.Name}{Separator}{scope.Name}",
                Name = scope.DisplayName,
                Group = group,
            }));
        }

        return places;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeFileTemplate>> ListAsync(
        string profileId,
        ThemeDesignScope scope,
        string place,
        string search = null,
        ThemeFileTemplateShow show = ThemeFileTemplateShow.All,
        CancellationToken cancellationToken = default)
    {
        search = search?.Trim();

        // A file named for the admin, such as an editor, renders no page of the front end.
        return (await GetEntriesAsync(profileId, scope, place))
            .Where(entry => IsAdmin(scope) || entry.Template.IsAdmin != true)
            .Select(entry => entry.File)
            .Where(file => string.IsNullOrEmpty(search) ||
                file.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                file.RelativePath.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Where(file => show switch
            {
                ThemeFileTemplateShow.Liquid => file.IsLiquid,
                ThemeFileTemplateShow.Customized => file.IsOnSite || file.ProfileItemId is not null,
                ThemeFileTemplateShow.Changed => file.HasChanged,
                _ => true,
            })
            .ToArray();
    }

    /// <inheritdoc />
    public async Task<ThemeListPage<ThemeFileTemplate>> ListPageAsync(string profileId, ThemeDesignScope scope, string place, string search, ThemeFileTemplateShow show, int skip, int take, CancellationToken cancellationToken = default)
    {
        var files = await ListAsync(profileId, scope, place, search, show, cancellationToken);

        return new ThemeListPage<ThemeFileTemplate>(files.Skip(skip).Take(take).ToArray(), files.Count);
    }

    /// <inheritdoc />
    public async Task<ThemeFileTemplate> FindAsync(string profileId, ThemeDesignScope scope, string place, string name, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var (file, template) = (await GetEntriesAsync(profileId, scope, place))
            .FirstOrDefault(entry => string.Equals(entry.File.Name, name, StringComparison.OrdinalIgnoreCase));

        if (file is null)
        {
            return null;
        }

        file.Content = await _sourceTemplates.ReadAsync(template);

        if (template.CanClone && file.Content is not null)
        {
            file.Origin = new ThemeTemplateFile
            {
                ExtensionId = template.ExtensionId,
                RelativePath = template.RelativePath,
                Hash = SourceTemplatesService.ComputeHash(file.Content),
            };
        }

        return file;
    }

    private async Task<IReadOnlyList<(ThemeFileTemplate File, SourceTemplate Template)>> GetEntriesAsync(string profileId, ThemeDesignScope scope, string place)
    {
        var parts = place?.Split(Separator, 2);

        if (parts is not { Length: 2 } || !await CanReadAsync(scope) || _sourceTemplates.GetSource(parts[0]) is not { } source)
        {
            return [];
        }

        var profile = new ThemeProfileContent((await _store.FindAsync(profileId))?.Items);
        var entries = new List<(ThemeFileTemplate File, SourceTemplate Template)>();

        foreach (var entry in await _sourceTemplates.GetEntriesAsync(source, IsAdmin(scope), parts[1]))
        {
            var item = profile.FindTemplate(scope, entry.Template.Name);

            entries.Add((new ThemeFileTemplate
            {
                ProfileId = profileId,
                Scope = scope,
                Place = place,
                Name = entry.Template.Name,
                ExtensionName = GetExtensionName(entry.Template.ExtensionId),
                RelativePath = entry.Template.RelativePath,
                IsLiquid = entry.Template.IsLiquid,
                IsInUse = entry.Template.IsInUse,
                OverriddenBy = GetExtensionName(entry.Template.OverriddenBy),
                IsOnSite = entry.IsOverridden,
                ProfileItemId = item?.ItemId,
                HasChanged = item?.Origin is { } origin
                    ? await HasChangedAsync(origin, entry.Template)
                    : item is null && entry.IsSourceChanged,
            }, entry.Template));
        }

        return entries;
    }

    private async Task<bool> HasChangedAsync(ThemeTemplateFile origin, SourceTemplate template)
        => string.Equals(origin.ExtensionId, template.ExtensionId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(origin.RelativePath, template.RelativePath, StringComparison.OrdinalIgnoreCase) &&
            await _sourceTemplates.ReadAsync(template) is { } content &&
            SourceTemplatesService.ComputeHash(content) != origin.Hash;

    // Reading the files needs what changing the templates does.
    private Task<bool> CanReadAsync(ThemeDesignScope scope)
        => _access.CanManageAsync(ThemeProfileItemKinds.GetTemplateKind(scope));

    private string GetExtensionName(string extensionId)
        => string.IsNullOrEmpty(extensionId)
            ? null
            : _extensionManager.GetExtension(extensionId)?.Manifest?.Name ?? extensionId;

    private static bool IsAdmin(ThemeDesignScope scope)
        => scope == ThemeDesignScope.Admin;
}
