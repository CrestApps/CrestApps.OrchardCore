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
    private readonly ThemeDesignDraftStore _draftStore;

    internal readonly IStringLocalizer S;

    public ThemeFileTemplates(
        SourceTemplatesService sourceTemplates,
        IExtensionManager extensionManager,
        ThemeDesignAccess access,
        ThemeDesignDraftStore draftStore,
        IStringLocalizer<ThemeFileTemplates> stringLocalizer)
    {
        _sourceTemplates = sourceTemplates;
        _extensionManager = extensionManager;
        _access = access;
        _draftStore = draftStore;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeFileTemplatePlace>> ListPlacesAsync(ThemeDesignChangeKind kind)
    {
        if (!await CanReadAsync(kind))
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

            places.AddRange((await source.GetScopesAsync(IsAdmin(kind))).Select(scope => new ThemeFileTemplatePlace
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
        ThemeDesignChangeKind kind,
        string place,
        string search = null,
        ThemeFileTemplateShow show = ThemeFileTemplateShow.All)
    {
        search = search?.Trim();

        // A file named for the admin, such as an editor, renders no page of the front end.
        return (await GetEntriesAsync(kind, place))
            .Where(entry => IsAdmin(kind) || entry.Template.IsAdmin != true)
            .Select(entry => entry.File)
            .Where(file => string.IsNullOrEmpty(search) ||
                file.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                file.RelativePath.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Where(file => show switch
            {
                ThemeFileTemplateShow.Liquid => file.IsLiquid,
                ThemeFileTemplateShow.Customized => file.IsLive || file.IsInDraft,
                ThemeFileTemplateShow.Changed => file.HasChanged,
                _ => true,
            })
            .ToArray();
    }

    /// <inheritdoc />
    public async Task<ThemeFileTemplate> FindAsync(ThemeDesignChangeKind kind, string place, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var (file, template) = (await GetEntriesAsync(kind, place))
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

    private async Task<IReadOnlyList<(ThemeFileTemplate File, SourceTemplate Template)>> GetEntriesAsync(ThemeDesignChangeKind kind, string place)
    {
        var parts = place?.Split(Separator, 2);

        if (parts is not { Length: 2 } || !await CanReadAsync(kind) || _sourceTemplates.GetSource(parts[0]) is not { } source)
        {
            return [];
        }

        var draft = await _draftStore.GetAsync(_access.UserId);
        var scope = IsAdmin(kind) ? ThemeDesignScope.Admin : ThemeDesignScope.Site;

        return (await _sourceTemplates.GetEntriesAsync(source, IsAdmin(kind), parts[1]))
            .Select(entry => (new ThemeFileTemplate
            {
                Kind = kind,
                Place = place,
                Name = entry.Template.Name,
                ExtensionName = GetExtensionName(entry.Template.ExtensionId),
                RelativePath = entry.Template.RelativePath,
                IsLiquid = entry.Template.IsLiquid,
                IsInUse = entry.Template.IsInUse,
                OverriddenBy = GetExtensionName(entry.Template.OverriddenBy),
                IsLive = entry.IsOverridden,
                IsInDraft = draft?.FindTemplate(scope, entry.Template.Name) is not null,
                HasChanged = entry.IsSourceChanged,
            }, entry.Template))
            .ToArray();
    }

    // Site resources have no files, and reading the files needs what changing the templates does.
    private async Task<bool> CanReadAsync(ThemeDesignChangeKind kind)
        => kind != ThemeDesignChangeKind.SiteResource && await _access.CanManageAsync(kind);

    private string GetExtensionName(string extensionId)
        => string.IsNullOrEmpty(extensionId)
            ? null
            : _extensionManager.GetExtension(extensionId)?.Manifest?.Name ?? extensionId;

    private static bool IsAdmin(ThemeDesignChangeKind kind)
        => kind == ThemeDesignChangeKind.AdminTemplate;
}
