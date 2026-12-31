using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Core.Contents;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.ContentManagement.Routing;
using OrchardCore.Layers.Services;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// Reads the content types, lists and widgets of the site for the home page of a design.
/// </summary>
internal sealed partial class StarterDesignSectionSource : IStarterDesignSectionSource
{
    // More would make a page of lists instead of a home page.
    private const int MaxChosen = 3;

    private readonly IContentDefinitionManager _definitionManager;
    private readonly IContentManager _contentManager;
    private readonly ISession _session;
    private readonly ISiteService _siteService;
    private readonly ContentCardReader _reader;
    private readonly ILayerService _layerService;
    private readonly AutorouteOptions _autorouteOptions;

    public StarterDesignSectionSource(
        IContentDefinitionManager definitionManager,
        IContentManager contentManager,
        ISession session,
        ISiteService siteService,
        ContentCardReader reader,
        IEnumerable<ILayerService> layerServices,
        IOptions<AutorouteOptions> autorouteOptions)
    {
        _definitionManager = definitionManager;
        _contentManager = contentManager;
        _session = session;
        _siteService = siteService;
        _reader = reader;
        _layerService = layerServices.LastOrDefault();
        _autorouteOptions = autorouteOptions.Value;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, string>> ListTypesAsync(CancellationToken cancellationToken = default)
        => (await _definitionManager.ListTypeDefinitionsAsync())
            .Where(CanBeShown)
            .OrderBy(definition => definition.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToDictionary(definition => definition.Name, definition => definition.DisplayName, StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public async Task<List<ThemeStarterDesignSection>> ChooseAsync(int max, CancellationToken cancellationToken = default)
    {
        var definitions = (await _definitionManager.ListTypeDefinitionsAsync()).ToArray();
        var homeId = HomeRouteContent.GetContentItemId(await _siteService.GetSiteSettingsAsync(), _autorouteOptions);
        var homeType = homeId is null ? null : (await _contentManager.GetAsync(homeId, VersionOptions.Latest))?.ContentType;

        // Only what has a public list is chosen: other items, such as the messages of a form, may be nobody's business. A
        // home page that is a list shows its items itself.
        var types = definitions
            .Where(definition => CanBeShown(definition) && definition.Name != homeType && HasPart(definition, "AutoroutePart"))
            .SelectMany(GetContainedTypes)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Except(definitions.Where(definition => definition.Name == homeType).SelectMany(GetContainedTypes), StringComparer.OrdinalIgnoreCase)
            .Where(name => definitions.Any(definition => definition.Name == name && CanBeShown(definition)))
            .ToArray();
        var sections = new List<ThemeStarterDesignSection>();

        foreach (var type in types)
        {
            if (sections.Count == Math.Min(max, MaxChosen))
            {
                break;
            }

            if (await _session.QueryIndex<ContentItemIndex>(index => index.ContentType == type && index.Latest).CountAsync(cancellationToken) > 0)
            {
                sections.Add(new ThemeStarterDesignSection { ContentType = type });
            }
        }

        return sections;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListHeldTypesAsync(string contentType, CancellationToken cancellationToken = default)
    {
        var definitions = (await _definitionManager.ListTypeDefinitionsAsync()).ToArray();

        if (definitions.FirstOrDefault(definition => string.Equals(definition.Name, contentType?.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } list)
        {
            return [];
        }

        var held = GetContainedTypes(list)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(name => definitions.Any(definition => definition.Name == name && CanBeShown(definition)))
            .ToArray();

        return held.Length > 0 && await _session.QueryIndex<ContentItemIndex>(index => index.ContentType == list.Name && index.Latest).CountAsync(cancellationToken) < 2
            ? held
            : [];
    }

    /// <inheritdoc />
    public Task<ThemeStarterDesignSectionOrder> GetOrderAsync(string contentType, CancellationToken cancellationToken = default)
        => _reader.GetOrderAsync(contentType);

    /// <inheritdoc />
    public Task<StarterDesignDates> ReadDatesAsync(string contentType, CancellationToken cancellationToken = default)
        => _reader.ReadDatesAsync(contentType, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeStarterDesignPrice>> ListPricesAsync(CancellationToken cancellationToken = default)
    {
        var prices = new List<ThemeStarterDesignPrice>();

        foreach (var definition in (await _definitionManager.ListTypeDefinitionsAsync()).Where(CanBeShown).OrderBy(definition => definition.Name, StringComparer.Ordinal))
        {
            prices.AddRange(await _reader.ListPricesAsync(definition.Name, cancellationToken));
        }

        return prices;
    }

    /// <inheritdoc />
    public async Task<int> CountWidgetsAsync(string zone, CancellationToken cancellationToken = default)
        => _layerService is null
            ? 0
            : (await _layerService.GetLayerWidgetsMetadataAsync(index => index.Published)).Count(widget => string.Equals(widget.Zone, zone, StringComparison.OrdinalIgnoreCase));

    // Menus and taxonomies are listed in the admin and are nothing to read. A name is written in a template, and a type that a
    // recipe brought can have any.
    private static bool CanBeShown(ContentTypeDefinition definition)
        => NamePattern().IsMatch(definition.Name) && !definition.HasStereotype() && definition.IsListable() && !HasPart(definition, "MenuPart") && !HasPart(definition, "TaxonomyPart");

    private static bool HasPart(ContentTypeDefinition definition, string name)
        => definition.Parts.Any(part => part.PartDefinition.Name == name);

    private static IEnumerable<string> GetContainedTypes(ContentTypeDefinition definition)
        => definition.Parts
            .Where(part => part.PartDefinition.Name == "ListPart")
            .SelectMany(part => ((part.Settings as JsonObject)?["ListPartSettings"] as JsonObject)?["ContainedContentTypes"] as JsonArray ?? [])
            .Select(name => name?.ToString())
            .OfType<string>();

    [GeneratedRegex(@"^[\p{L}\p{N}_-]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
}
