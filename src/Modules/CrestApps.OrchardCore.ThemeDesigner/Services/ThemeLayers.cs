using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Json;
using OrchardCore.Layers.Models;
using OrchardCore.Layers.Services;
using OrchardCore.Rules;
using OrchardCore.Rules.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Reads and changes the site's layers, which are Orchard Core's own: the widgets of every profile and those of the site
/// share them. A change applies at once, also to the widgets visitors see.
/// </summary>
internal sealed class ThemeLayers
{
    /// <summary>
    /// How long the name of a layer can be.
    /// </summary>
    public const int MaxNameLength = 255;

    private readonly ILayerService _layerService;
    private readonly ThemeWidgets _widgets;
    private readonly ThemeProfileStore _store;
    private readonly IConditionIdGenerator _conditionIdGenerator;
    private readonly JsonSerializerOptions _serializerOptions;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public ThemeLayers(
        ILayerService layerService,
        ThemeWidgets widgets,
        ThemeProfileStore store,
        IConditionIdGenerator conditionIdGenerator,
        IOptions<DocumentJsonSerializerOptions> serializerOptions,
        ILogger<ThemeLayers> logger,
        IStringLocalizer<ThemeLayers> stringLocalizer)
    {
        _layerService = layerService;
        _widgets = widgets;
        _store = store;
        _conditionIdGenerator = conditionIdGenerator;
        _serializerOptions = serializerOptions.Value.SerializerOptions;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the layers by name, each with what uses it.
    /// </summary>
    public async Task<IReadOnlyList<ThemeLayer>> ListAsync()
    {
        var layers = (await _layerService.GetLayersAsync()).Layers;
        var uses = await GetUsesAsync();

        // Visitors see the published version of a widget, whose draft can be in another layer.
        var siteWidgets = (await _layerService.GetLayerWidgetsMetadataAsync(index => index.Latest || index.Published)).ToArray();

        return layers
            .Select(layer => new ThemeLayer
            {
                Name = layer.Name,
                Description = layer.Description,
                Rule = IsReadable(layer) ? layer.LayerRule ?? new Rule() : null,
                Profiles = [.. uses[layer.Name]],
                SiteWidgetCount = siteWidgets.Where(widget => IsNamed(layer, widget.Layer)).DistinctBy(widget => widget.ContentItem?.ContentItemId ?? (object)widget).Count(),
            })
            .OrderBy(layer => layer.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Gets a layer with what uses it, or <see langword="null"/> when the site has none by that name.
    /// </summary>
    /// <param name="name">The name.</param>
    public async Task<ThemeLayer> FindAsync(string name)
        => (await ListAsync()).FirstOrDefault(layer => string.Equals(layer.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Lists the names of the layers.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetNamesAsync()
        => (await _layerService.GetLayersAsync()).Layers.Select(layer => layer.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();

    /// <summary>
    /// Gets the conditions of the layers by name, except those that can't be read: their widgets then never show, rather
    /// than showing where they shouldn't.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, Rule>> GetRulesAsync()
        => (await _layerService.GetLayersAsync()).Layers
            .DistinctBy(layer => layer.Name, StringComparer.OrdinalIgnoreCase)
            .Where(layer => !string.IsNullOrEmpty(layer.Name) && layer.LayerRule is not null && IsReadable(layer))
            .ToDictionary(layer => layer.Name, layer => layer.LayerRule, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets a layer to edit its conditions. The rule editor finds one by its identifier, which those that came with a recipe
    /// may lack, so they get it first.
    /// </summary>
    /// <param name="name">The name.</param>
    public async Task<ThemeLayer> FindToEditAsync(string name)
    {
        var layer = await FindAsync(name);

        if (layer?.Rule is { } rule && !HasIdentifiers(rule))
        {
            await ChangeAsync(layer.Name, changed =>
            {
                layer.Rule = changed.LayerRule;

                return true;
            });
        }

        return layer;
    }

    /// <summary>
    /// Gets whether the site has a layer. One can be gone while a widget is still in it, because Orchard Core's own page
    /// only looks at the widgets of the site before it deletes one.
    /// </summary>
    /// <param name="name">The name.</param>
    public async Task<bool> ExistsAsync(string name)
        => (await _layerService.GetLayersAsync()).Layers.Exists(layer => IsNamed(layer, name));

    /// <summary>
    /// Adds a layer without conditions, whose widgets never show until it has some.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="description">What the layer is for.</param>
    public async Task<ThemeDesignResult> AddAsync(string name, string description)
    {
        name = name?.Trim();

        if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength)
        {
            return ThemeDesignResult.Failed(S["Enter a name of up to {0} characters for the layer.", MaxNameLength]);
        }

        var document = await _layerService.LoadLayersAsync();

        if (document.Layers.Exists(layer => IsNamed(layer, name)))
        {
            return ThemeDesignResult.Failed(S["The site has a layer named '{0}' already.", name]);
        }

        if (GetRefusal(document.Layers) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        var added = new Layer { Name = name, Description = Clean(description), LayerRule = new Rule() };

        Identify(added.LayerRule);
        document.Layers.Add(added);
        await _layerService.UpdateAsync(document);

        return ThemeDesignResult.Success(name);
    }

    /// <summary>
    /// Changes a layer.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="change">Changes the layer, and says whether it could.</param>
    /// <returns>The outcome, or <see langword="null"/> when there is no such layer or it couldn't be changed.</returns>
    public Task<ThemeDesignResult> ChangeAsync(string name, Func<Layer, bool> change)
        => ChangeAsync(name, layer => Task.FromResult(change(layer)));

    /// <inheritdoc cref="ChangeAsync(string, Func{Layer, bool})" />
    public async Task<ThemeDesignResult> ChangeAsync(string name, Func<Layer, Task<bool>> change)
    {
        var document = await _layerService.LoadLayersAsync();

        if (document.Layers.Find(layer => IsNamed(layer, name)) is not { } found)
        {
            return null;
        }

        if (GetRefusal(document.Layers) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        found.LayerRule ??= new Rule();

        if (!await change(found))
        {
            return null;
        }

        found.Description = Clean(found.Description);
        Identify(found.LayerRule);
        await _layerService.UpdateAsync(document);

        return ThemeDesignResult.Success(found.Name);
    }

    /// <summary>
    /// Counts the widgets the site has of its own that visitors see, with every profile.
    /// </summary>
    public async Task<int> CountSiteWidgetsAsync()
        => (await _layerService.GetLayerWidgetsMetadataAsync(index => index.Published)).Count();

    /// <summary>
    /// Deletes a layer, unless a widget is in it: one of a profile as it is saved or as it is published, or one of the
    /// site.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The outcome, or <see langword="null"/> when there is no such layer.</returns>
    public async Task<ThemeDesignResult> DeleteAsync(string name)
    {
        if (await FindAsync(name) is not { } layer)
        {
            return null;
        }

        var errors = new List<string>();

        if (layer.Profiles.Count > 0)
        {
            errors.Add(S["The layer '{0}' can't be deleted, because widgets of these profiles are in it: {1}. Move them to another layer first, and publish the profile again if visitors see it.", layer.Name, string.Join(", ", layer.Profiles.Select(profile => profile.ProfileName))]);
        }

        if (layer.SiteWidgetCount > 0)
        {
            errors.Add(S.Plural(layer.SiteWidgetCount, "The layer '{1}' can't be deleted, because 1 of the site's own widgets is in it. Move it to another layer and publish it first.", "The layer '{1}' can't be deleted, because {0} of the site's own widgets are in it. Move them to another layer and publish them first.", layer.Name));
        }

        var document = await _layerService.LoadLayersAsync();

        if (GetRefusal(document.Layers.Where(other => !IsNamed(other, name))) is { } refusal)
        {
            errors.Add(refusal);
        }

        if (errors.Count > 0)
        {
            return ThemeDesignResult.Failed(errors);
        }

        document.Layers.RemoveAll(other => IsNamed(other, name));
        await _layerService.UpdateAsync(document);

        return ThemeDesignResult.Success(layer.Name);
    }

    /// <summary>
    /// Writes the layers that the widgets of some profiles are in, as Orchard Core exports a layer, so another site can add
    /// those it doesn't have.
    /// </summary>
    /// <param name="items">The items of the profiles.</param>
    public async Task<JsonArray> ExportAsync(IEnumerable<ThemeProfileItem> items)
    {
        var used = items.Select(item => _widgets.Read(item)?.Layer).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var layers = new JsonArray();

        foreach (var layer in (await _layerService.GetLayersAsync()).Layers.Where(layer => used.Contains(layer.Name)))
        {
            if (IsReadable(layer))
            {
                layers.Add(JsonSerializer.SerializeToNode(layer, _serializerOptions));
            }
            else
            {
                _logger.LogWarning("The layer '{Name}' isn't exported, because a feature that brings one of its conditions is off.", layer.Name.SanitizeLogValue());
            }
        }

        return layers;
    }

    /// <summary>
    /// Adds the layers of an export that the site doesn't have. One it has by the same name stays as it is.
    /// </summary>
    /// <param name="layers">The layers.</param>
    /// <returns>Why some aren't added.</returns>
    public async Task<IReadOnlyList<string>> ImportAsync(JsonArray layers)
    {
        var errors = new List<string>();
        var found = new List<Layer>();
        var document = await _layerService.LoadLayersAsync();

        foreach (var node in layers)
        {
            var name = (node as JsonObject)?[nameof(Layer.Name)]?.ToString().Trim();

            if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength)
            {
                errors.Add(S["Every layer needs a name of up to {0} characters.", MaxNameLength]);

                continue;
            }

            if (document.Layers.Concat(found).Any(layer => IsNamed(layer, name)))
            {
                continue;
            }

            if (Read(node) is not { } added)
            {
                errors.Add(S["The layer '{0}' isn't added, because its conditions can't be read. The feature that brings one of them may be off.", name]);

                continue;
            }

            added.Name = name;
            added.Description = Clean(added.Description);
            added.LayerRule ??= new Rule();
            Identify(added.LayerRule);
            found.Add(added);
        }

        if (found.Count == 0)
        {
            return errors;
        }

        if (GetRefusal(document.Layers) is { } refusal)
        {
            return [.. errors, refusal];
        }

        document.Layers.AddRange(found);
        await _layerService.UpdateAsync(document);

        return errors;
    }

    /// <summary>
    /// Gets whether every condition of a layer is known. A condition of a feature that is off is read as a bare one, without
    /// its settings, so the layer says less than it should and none of its widgets show.
    /// </summary>
    /// <param name="layer">The layer.</param>
    public static bool IsReadable(Layer layer)
        => layer.LayerRule is null || !HasUnknownCondition(layer.LayerRule);

    /// <summary>
    /// Gets whether a layer has a name, whichever capitals are used.
    /// </summary>
    /// <param name="layer">The layer.</param>
    /// <param name="name">The name.</param>
    public static bool IsNamed(Layer layer, string name)
        => string.Equals(layer.Name, name, StringComparison.OrdinalIgnoreCase);

    private static bool HasIdentifiers(Condition condition)
        => !string.IsNullOrEmpty(condition.ConditionId) && (condition is not ConditionGroup group || group.Conditions.All(HasIdentifiers));

    private static bool HasUnknownCondition(ConditionGroup group)
        => group.Conditions.Any(condition => condition.GetType() == typeof(Condition) || condition is ConditionGroup inner && HasUnknownCondition(inner));

    private static string Clean(string description)
        => string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    private Layer Read(JsonNode node)
    {
        try
        {
            return node.Deserialize<Layer>(_serializerOptions) is { } layer && IsReadable(layer) ? layer : null;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "A layer of an import can't be read.");

            return null;
        }
    }

    // All layers are one document, so saving one of them writes the others too, without the settings of the conditions that
    // couldn't be read.
    private string GetRefusal(IEnumerable<Layer> layers)
        => layers.FirstOrDefault(layer => !IsReadable(layer)) is { } unreadable
            ? S["Nothing is saved, because the layer '{0}' has a condition of a feature that is off, and saving would lose its settings. Turn that feature on again, or delete that layer.", unreadable.Name]
            : null;

    private async Task<ILookup<string, ThemeLayerProfile>> GetUsesAsync()
    {
        var published = await _store.GetPublishedAsync();
        var publishedNames = GetUsed(published.Content);
        var uses = new List<(string Layer, ThemeLayerProfile Profile)>();

        foreach (var profile in await _store.ListAsync())
        {
            var saved = GetUsed(new ThemeProfileContent(profile.Items));
            var isPublished = profile.ProfileId == published.ProfileId;

            uses.AddRange((isPublished ? saved.Union(publishedNames, StringComparer.OrdinalIgnoreCase) : saved)
                .Select(layer => (layer, new ThemeLayerProfile(
                    profile.ProfileId,
                    profile.Name,
                    IsSaved: saved.Contains(layer),
                    IsPublished: isPublished && publishedNames.Contains(layer)))));
        }

        return uses
            .OrderBy(use => use.Profile.ProfileName, StringComparer.CurrentCultureIgnoreCase)
            .ToLookup(use => use.Layer, use => use.Profile, StringComparer.OrdinalIgnoreCase);
    }

    private HashSet<string> GetUsed(ThemeProfileContent content)
        => _widgets.List(content).Select(entry => entry.Widget.Layer).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);

    // The rule editor finds a condition by its identifier, which one that is written by hand may lack.
    private void Identify(Condition condition)
    {
        if (string.IsNullOrEmpty(condition.ConditionId))
        {
            _conditionIdGenerator.GenerateUniqueId(condition);
        }

        if (condition is ConditionGroup group)
        {
            foreach (var inner in group.Conditions)
            {
                Identify(inner);
            }
        }
    }
}
