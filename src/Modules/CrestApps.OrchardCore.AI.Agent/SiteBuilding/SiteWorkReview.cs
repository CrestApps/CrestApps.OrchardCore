using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Orchestration;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Core.Contents;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.ContentManagement.Routing;
using OrchardCore.Settings;
using YesSql;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent.SiteBuilding;

/// <summary>
/// Reads what the person made in the chat a tool runs in, and says what of it visitors can't see. It reads the site and
/// not what an agent said, so an item that no page shows is not reported as part of a finished site.
/// </summary>
internal sealed class SiteWorkReview
{
    private const int MaxItems = 500;

    private const int MaxNames = 5;

    private static readonly SiteWorkReview _nothing = new([], null, null);

    private readonly ILookup<ContentTypeDefinition, ContentItem> _items;
    private readonly ThemeProfile _profile;
    private readonly string _homeContentItemId;
    private readonly Lazy<string> _content;

    private SiteWorkReview(IEnumerable<(ContentTypeDefinition Definition, ContentItem Item)> items, ThemeProfile profile, string homeContentItemId)
    {
        _items = items.ToLookup(item => item.Definition, item => item.Item);
        _profile = profile;
        _homeContentItemId = homeContentItemId;

        // An item has its own ID outside of its content, so a match is always another one that names it.
        _content = new Lazy<string>(() => string.Join('\n', _items.SelectMany(type => type).Select(item => ((JsonObject)item.Content).ToJsonString())));
    }

    /// <summary>
    /// Gets the content types with items that were made or changed since the chat began and that only show where a page lists them.
    /// </summary>
    public IReadOnlyList<(ContentTypeDefinition Definition, IReadOnlyList<ContentItem> Items)> WithoutPage
        => [.. _items.Where(type => ContentItemVisibility.NeedsAPlace(type.Key)).Select(type => (type.Key, (IReadOnlyList<ContentItem>)[.. type]))];

    /// <summary>
    /// Reads the content items the person made or changed since the chat began. Outside a chat there are none.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="cancellationToken">The token that stops it.</param>
    public static async Task<SiteWorkReview> ReadAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);

        var scope = AIInvocationScope.Current;
        var startedUtc = scope?.ChatSession?.CreatedUtc ?? scope?.ChatInteraction?.CreatedUtc;
        var user = AIToolCallerPrincipal.Get(services);

        if (startedUtc is null ||
            startedUtc.Value == default ||
            user?.Identity?.IsAuthenticated != true ||
            services.GetService<IContentDefinitionManager>() is not { } definitionManager)
        {
            return _nothing;
        }

        // Others work on the site too, and visitors send forms.
        var userName = user.Identity.Name;
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var since = startedUtc.Value;
        var session = services.GetRequiredService<YSession>();

        await session.FlushAsync(cancellationToken);

        var items = await session
            .Query<ContentItem, ContentItemIndex>(index => index.Latest && index.ModifiedUtc >= since)
            .OrderByDescending(index => index.ModifiedUtc)
            .Take(MaxItems)
            .ListAsync(services.GetRequiredService<IContentManager>());
        var definitions = (await definitionManager.ListTypeDefinitionsAsync()).ToDictionary(definition => definition.Name, StringComparer.OrdinalIgnoreCase);
        var profiles = services.GetService<IThemeProfileManager>();
        var site = await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync();

        return new SiteWorkReview(
            items
                .Where(item => definitions.ContainsKey(item.ContentType) && (string.Equals(item.Author, userName, StringComparison.OrdinalIgnoreCase) || (userId is not null && item.Owner == userId)))
                .Select(item => (definitions[item.ContentType], item))
                .OrderBy(item => item.Item2.CreatedUtc),
            profiles is null ? null : await profiles.GetCurrentAsync(cancellationToken),
            HomeRouteContent.GetContentItemId(site, services.GetRequiredService<IOptions<AutorouteOptions>>().Value));
    }

    /// <summary>
    /// Says everything that visitors can't see, for the assistant that reports to the person.
    /// </summary>
    /// <returns>The text, or <see langword="null"/> when there is nothing to say.</returns>
    public string Describe()
    {
        List<string> facts = [.. FindItemsNowhere(), .. FindPagesWithOnlyTitle()];

        if (FindWrongSections(_profile?.StarterDesign?.Settings?.Sections) is { } sections)
        {
            facts.Add(sections);
        }

        if (DescribeDrafts() is { } drafts)
        {
            facts.Add(drafts);
        }

        return facts.Count == 0
            ? null
            : "The site itself says this about what was made or changed since this chat began. It counts more than the report above:\n- " +
                string.Join("\n- ", facts) +
                "\nHave what the person asked for put right before you finish. Tell the person about what is still so, and never say that something is on the site when this says that it isn't.";
    }

    /// <summary>
    /// Finds items that no page shows: they have no address, no list holds them, and the design doesn't name them.
    /// </summary>
    public IEnumerable<string> FindItemsNowhere()
        => WithoutPage
            .Select(type => (type.Definition, Items: type.Items.Where(item => !ContentItemVisibility.IsInList(item) && !IsPicked(item)).ToArray()))
            .Where(type => type.Items.Length > 0 && !IsShownByDesign(type.Definition.Name))
            .Select(type => DescribeNowhere(type.Definition, type.Items, _profile?.StarterDesign is not null));

    /// <summary>
    /// Says that no page shows these items, and how to change that.
    /// </summary>
    /// <param name="definition">The content type.</param>
    /// <param name="items">The items.</param>
    /// <param name="hasStarterDesign">Whether the site has a design with sections of its own on the home page.</param>
    public static string DescribeNowhere(ContentTypeDefinition definition, IReadOnlyCollection<ContentItem> items, bool hasStarterDesign)
        => $"No page shows {DescribeItems(definition, items)}: the type '{definition.Name}' has no address of its own, and no list holds them{(hasStarterDesign ? ", and the home page of the design has no section for them" : null)}. Make a type for the page that lists them, such as {definition.Name}List, with Title, Autoroute and List parts, and one item of it, and put each item in it with listContentItemId of createOrUpdateContentItem.";

    /// <summary>
    /// Finds a home page that shows only what was on the site before, and not what was made for it.
    /// </summary>
    /// <param name="sections">The sections of the design.</param>
    public string FindWrongSections(IReadOnlyCollection<ThemeStarterDesignSection> sections)
    {
        if (sections is not { Count: > 0 } || _items.Any(type => sections.Any(section => string.Equals(section.ContentType, type.Key.Name, StringComparison.OrdinalIgnoreCase))))
        {
            return null;
        }

        var made = _items
            .Where(type => !type.Key.HasStereotype() && (ContentItemVisibility.NeedsAPlace(type.Key) || type.Any(ContentItemVisibility.IsInList)))
            .Select(type => type.Key.Name)
            .ToArray();

        return made.Length == 0
            ? null
            : $"The home page of the design shows {string.Join(", ", sections.Select(section => section.ContentType).Distinct(StringComparer.OrdinalIgnoreCase))}, and none of that was made since this chat began. It doesn't show {string.Join(", ", made)}, which was. Call {ThemeDesign.ApplyStarterDesignTool.TheName} again with sections that name the ones visitors come for.";
    }

    private IEnumerable<string> FindPagesWithOnlyTitle()
        => _items
            .SelectMany(type => type
                .Where(item => item.ContentItemId != _homeContentItemId && ContentItemVisibility.HasOnlyTitle(item, type.Key))
                .Select(item => $"The page '{item.DisplayText}' ({item.ContentItemId}, a {item.ContentType}) shows only its title. {HowToFill}"))
            .Take(MaxNames);

    /// <summary>
    /// What a page with only a title needs.
    /// </summary>
    public const string HowToFill = "Give it its text or widgets. A page that lists things, such as drinks or events, needs a type of its own with a List part, and the items in that list.";

    private string DescribeDrafts()
    {
        var drafts = _items
            .Where(type => !type.Key.HasStereotype())
            .Select(type => (Definition: type.Key, Items: type.Where(item => !item.Published).ToArray()))
            .Where(type => type.Items.Length > 0)
            .Select(type => DescribeItems(type.Definition, type.Items))
            .ToArray();

        return drafts.Length == 0
            ? null
            : $"These have changes that are only a draft, which visitors don't see until it is published: {string.Join("; ", drafts)}.";
    }

    // A page can show an item by its ID, such as one that a content picker field holds.
    private bool IsPicked(ContentItem contentItem)
        => _content.Value.Contains(contentItem.ContentItemId, StringComparison.Ordinal);

    private bool IsShownByDesign(string contentType)
        => _profile?.StarterDesign?.Settings?.Sections?.Exists(section => string.Equals(section.ContentType, contentType, StringComparison.OrdinalIgnoreCase)) == true ||
            _profile?.Items.Any(item => item.Kind == ThemeProfileItemKinds.SiteTemplate &&
                !item.Hidden &&
                (item.Content?.Contains($"\"{contentType}\"", StringComparison.OrdinalIgnoreCase) == true || item.Content?.Contains($"'{contentType}'", StringComparison.OrdinalIgnoreCase) == true)) == true;

    private static string DescribeItems(ContentTypeDefinition definition, IReadOnlyCollection<ContentItem> items)
    {
        var names = string.Join(", ", items.Take(MaxNames).Select(item => $"'{item.DisplayText}'"));

        return items.Count > MaxNames
            ? $"{items.Count} {definition.Name} items, such as {names}"
            : $"the {definition.Name} {(items.Count == 1 ? "item" : "items")} {names}";
    }
}
