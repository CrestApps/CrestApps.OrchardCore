using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Indexing;
using CrestApps.OrchardCore.AI.Agent.Roles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Entities;
using OrchardCore.Indexing;
using OrchardCore.Indexing.Core;
using OrchardCore.Indexing.Core.Models;
using OrchardCore.Indexing.Models;
using OrchardCore.Lists.Models;
using OrchardCore.Search.Abstractions;
using OrchardCore.Search.Models;
using OrchardCore.Security;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Agent.Search;

/// <summary>
/// Makes the search page of the site work, in the steps of the recipe Orchard Core ships for its blog: an index of the
/// site's content, the search settings that name it, and the permission visitors need to search it.
/// </summary>
public sealed class SetUpSiteSearchTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setUpSiteSearch";

    /// <summary>
    /// The path of the site's search page.
    /// </summary>
    internal const string SearchPath = "/search";

    private const string DefaultName = "Search";

    private const string DefaultIndexName = "search";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentTypes": {
          "type": "array",
          "items": {
            "type": "string"
          },
          "description": "The technical names of the content types visitors can find. When left out: every type whose items are pages, and the types in their lists."
        },
        "providerName": {
          "type": "string",
          "description": "The search provider, for example Lucene, when the site has more than one. Lucene is taken when it is there."
        },
        "pageTitle": {
          "type": "string",
          "description": "The title of the search page, for example Search our site."
        },
        "placeholder": {
          "type": "string",
          "description": "The hint in the empty search box, for example What are you looking for?"
        },
        "allowVisitors": {
          "type": "boolean",
          "description": "Whether visitors who are not signed in may search. True when left out."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Makes the site's own search page at /search work, all in one call: makes or completes an index of the published content, puts the text of widgets and text fields in it, names it in the search settings, and lets visitors search it. Use it whenever visitors should be able to search the site, and never make a page of your own for it. The features OrchardCore.Search and a provider, such as OrchardCore.Lucene, must be on. Afterwards add a link to ~/search to the menu. It can be called again, such as after a content type was added.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!AgentToolArguments.TryReadStrings(arguments, "contentTypes", out var requestedTypes))
        {
            return "Nothing was changed: contentTypes must be a list of content type names.";
        }

        var contentDefinitionManager = services.GetRequiredService<IContentDefinitionManager>();
        var definitions = (await contentDefinitionManager.ListTypeDefinitionsAsync()).ToArray();
        var unknownTypes = (requestedTypes ?? []).Where(name => !definitions.Any(definition => string.Equals(definition.Name, name, StringComparison.OrdinalIgnoreCase))).ToArray();

        if (unknownTypes.Length > 0)
        {
            return $"Nothing was changed: there is no content type named {string.Join(", ", unknownTypes.Select(name => $"'{name}'"))}.";
        }

        var allowVisitors = arguments.GetFirstValueOrDefault("allowVisitors", true);
        var types = requestedTypes is { Count: > 0 }
            ? definitions.Where(definition => requestedTypes.Contains(definition.Name, StringComparer.OrdinalIgnoreCase)).ToArray()
            : await GetTypesWithPagesAsync(services, definitions, allowVisitors);

        if (types.Length == 0)
        {
            return "Nothing was changed: no content type has pages (AutoroutePart) yet. Make the content first, or give contentTypes.";
        }

        var siteService = services.GetRequiredService<ISiteService>();
        var indexProfileManager = services.GetRequiredService<IIndexProfileManager>();
        var settings = (await siteService.GetSiteSettingsAsync()).GetOrCreate<SearchSettings>();
        var typeNames = types.Select(type => type.Name).ToArray();
        var previousIndex = settings.DefaultIndexProfileName;
        var (indexProfile, freeName) = await FindIndexAsync(services, indexProfileManager, previousIndex, typeNames, allowVisitors);
        var error = await SaveIndexAsync(arguments, services, indexProfile, freeName, typeNames, cancellationToken);

        if (error is not null)
        {
            return error;
        }

        indexProfile ??= await indexProfileManager.FindByNameAsync(freeName);

        if (indexProfile is null)
        {
            return "Nothing was changed: the index could not be made. The site's log has the reason.";
        }

        var changedTypes = await AddTextAsync(contentDefinitionManager, definitions, types);

        // Every item is read again, because the index has new content types or their items new words.
        await indexProfileManager.ResetAsync(indexProfile);
        await indexProfileManager.UpdateAsync(indexProfile);
        IndexProfileSynchronization.Queue(indexProfile);

        var site = await siteService.LoadSiteSettingsAsync();
        site.Alter<SearchSettings>(searchSettings =>
        {
            searchSettings.DefaultIndexProfileName = indexProfile.Name;

            if (arguments.TryGetFirstString("pageTitle", out var pageTitle))
            {
                searchSettings.PageTitle = pageTitle.Trim();
            }

            if (arguments.TryGetFirstString("placeholder", out var placeholder))
            {
                searchSettings.Placeholder = placeholder.Trim();
            }
        });
        await siteService.UpdateSiteSettingsAsync(site);

        var visitorsMaySearch = allowVisitors && await LetVisitorsSearchAsync(services, indexProfile);
        var pageInTheWay = await ContentItemRoutes.FindAsync(services, SearchPath, cancellationToken) is [var route, ..] ? route.ContentItemId : null;

        await AgentToolSession.CommitAsync(arguments, cancellationToken);

        return AgentToolResults.Json(new
        {
            saved = true,
            searchPage = SearchPath,
            menuUrl = "~" + SearchPath,
            index = indexProfile.Name,
            provider = indexProfile.ProviderName,
            replacedIndex = string.IsNullOrEmpty(previousIndex) || previousIndex == indexProfile.Name
                ? null
                : previousIndex,
            contentTypes = types.Select(type => type.Name),
            textAddedForContentTypes = changedTypes.Count > 0
                ? changedTypes
                : null,
            visitorsMaySearch,
            contentItemAtSearchPage = pageInTheWay,
            note = (pageInTheWay is null
                ? string.Empty
                : $"The content item '{pageInTheWay}' has the address {SearchPath} and is in the way of the search page: delete it or change its address. ")
                + "Indexing starts when this reply ends and covers published items only. In a later message, search for a word of the site with searchIndex to check it.",
        });
    }

    // The types a visitor opens by an address, and what their lists hold, such as the drinks of a menu page. A list can hold
    // what visitors may not see, such as the applications for a job.
    private static async Task<ContentTypeDefinition[]> GetTypesWithPagesAsync(IServiceProvider services, ContentTypeDefinition[] definitions, bool allowVisitors)
    {
        var pages = definitions
            .Where(definition => string.IsNullOrEmpty(definition.GetStereotype()) && definition.Parts.Any(part => part.PartDefinition?.Name == "AutoroutePart"))
            .ToArray();
        var listed = pages
            .SelectMany(definition => definition.Parts)
            .Where(part => part.PartDefinition?.Name == nameof(ListPart))
            .SelectMany(part => part.GetSettings<ListPartSettings>().ContainedContentTypes ?? [])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var authorizationService = services.GetRequiredService<IAuthorizationService>();
        var visitor = new ClaimsPrincipal(new ClaimsIdentity());
        var types = new List<ContentTypeDefinition>();

        foreach (var definition in definitions.Where(definition => pages.Contains(definition) || listed.Contains(definition.Name)))
        {
            if (!allowVisitors || await authorizationService.AuthorizeContentTypeAsync(visitor, CommonPermissions.ViewContent, definition))
            {
                types.Add(definition);
            }
        }

        return [.. types];
    }

    // The index the search page uses already, or the one an earlier call made, when it may be shown to the people who search.
    // Otherwise the search gets an index of its own, under a name that is free.
    private static async Task<(IndexProfile IndexProfile, string FreeName)> FindIndexAsync(IServiceProvider services, IIndexProfileManager indexProfileManager, string currentName, string[] typeNames, bool allowVisitors)
    {
        if (!string.IsNullOrEmpty(currentName) &&
            await indexProfileManager.FindByNameAsync(currentName) is { } current &&
            await CanUseAsync(services, current, typeNames, allowVisitors))
        {
            return (current, null);
        }

        for (var number = 1; ; number++)
        {
            var name = number == 1 ? DefaultName : $"{DefaultName} {number}";

            if (await indexProfileManager.FindByNameAsync(name) is not { } indexProfile)
            {
                return (null, name);
            }

            if (await CanUseAsync(services, indexProfile, typeNames, allowVisitors))
            {
                return (indexProfile, null);
            }
        }
    }

    // An index that visitors can't search yet can hold drafts, or content that is not for them: opening it would show both.
    private static async Task<bool> CanUseAsync(IServiceProvider services, IndexProfile indexProfile, string[] typeNames, bool allowVisitors)
    {
        if (!IndexProfileContent.IndexesContent(indexProfile) || services.GetKeyedService<ISearchService>(indexProfile.ProviderName) is null)
        {
            return false;
        }

        if (!allowVisitors ||
            (await RoleToolSupport.FindRoleAsync(services, OrchardCoreConstants.Roles.Anonymous) is { } visitors &&
                RoleToolSupport.GetAssignedPermissionNames(visitors).Contains(IndexingPermissions.CreateDynamicPermission(indexProfile).Name, StringComparer.OrdinalIgnoreCase)))
        {
            return true;
        }

        return indexProfile.TryGet<ContentIndexMetadata>(out var metadata) &&
            !metadata.IndexLatest &&
            (metadata.IndexedContentTypes ?? []).All(name => typeNames.Contains(name, StringComparer.OrdinalIgnoreCase));
    }

    // Returns what went wrong, or null.
    private static async Task<string> SaveIndexAsync(AIFunctionArguments arguments, IServiceProvider services, IndexProfile indexProfile, string freeName, string[] typeNames, CancellationToken cancellationToken)
    {
        var call = new Dictionary<string, object>();

        if (indexProfile is not null)
        {
            var indexed = indexProfile.TryGet<ContentIndexMetadata>(out var metadata) ? metadata.IndexedContentTypes ?? [] : [];

            if (typeNames.All(name => indexed.Contains(name, StringComparer.OrdinalIgnoreCase)) && !IndexProfileAnalyzers.IsMissing(services, indexProfile))
            {
                return null;
            }

            call["id"] = indexProfile.Id;
            call["indexedContentTypes"] = indexed.Union(typeNames, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        else
        {
            arguments.TryGetFirstString("providerName", out var providerName);

            var providers = services.GetRequiredService<IOptions<IndexingOptions>>().Value.Sources.Values
                .Where(source => source.Type == IndexingConstants.ContentsIndexSource && services.GetKeyedService<ISearchService>(source.ProviderName) is not null)
                .Select(source => source.ProviderName)
                .ToArray();
            var provider = string.IsNullOrWhiteSpace(providerName)
                ? providers.FirstOrDefault(name => name == "Lucene") ?? providers.FirstOrDefault()
                : providers.FirstOrDefault(name => string.Equals(name, providerName.Trim(), StringComparison.OrdinalIgnoreCase));

            if (provider is null)
            {
                return providers.Length == 0
                    ? "Nothing was changed: no search provider is on. Enable the feature OrchardCore.Lucene, which needs no other service, and call this again in a later message."
                    : $"Nothing was changed: there is no search provider '{providerName}'. The site has: {string.Join(", ", providers)}.";
            }

            call["name"] = freeName;
            call["indexName"] = await GetFreeIndexNameAsync(services.GetRequiredService<IIndexProfileStore>(), provider);
            call["providerName"] = provider;
            call["type"] = IndexingConstants.ContentsIndexSource;
            call["indexedContentTypes"] = typeNames;
            call["culture"] = "any";
            call["indexLatest"] = false;
        }

        var result = (await new SaveIndexProfileTool().InvokeAsync(new AIFunctionArguments(call) { Services = services }, cancellationToken))?.ToString();

        return result?.StartsWith('{') == true
            ? null
            : result ?? "Nothing was changed: the index could not be saved.";
    }

    private static async Task<string> GetFreeIndexNameAsync(IIndexProfileStore store, string provider)
    {
        var name = DefaultIndexName;

        for (var number = 2; await store.FindByIndexNameAndProviderAsync(name, provider) is not null; number++)
        {
            name = $"{DefaultIndexName}{number}";
        }

        return name;
    }

    private static async Task<List<string>> AddTextAsync(IContentDefinitionManager contentDefinitionManager, ContentTypeDefinition[] definitions, ContentTypeDefinition[] types)
    {
        // The words of a page made of widgets are in the widgets.
        var withNested = types.Any(SearchableText.HasNestedItems)
            ? types.Union(definitions.Where(definition => string.Equals(definition.GetStereotype(), "Widget", StringComparison.OrdinalIgnoreCase)))
            : types;
        var changed = new List<string>();

        foreach (var type in withNested.ToArray())
        {
            if (SearchableText.GetSettings(type) is not { } settings)
            {
                continue;
            }

            await contentDefinitionManager.AlterTypeDefinitionAsync(type.Name, builder => builder.MergeSettings(settings));
            changed.Add(type.Name);
        }

        return changed;
    }

    private static async Task<bool> LetVisitorsSearchAsync(IServiceProvider services, IndexProfile indexProfile)
    {
        var permission = IndexingPermissions.CreateDynamicPermission(indexProfile).Name;

        if (services.GetService<RoleManager<IRole>>() is not { } roleManager ||
            await RoleToolSupport.FindRoleAsync(services, OrchardCoreConstants.Roles.Anonymous) is not { } role)
        {
            return false;
        }

        if (!RoleToolSupport.GetAssignedPermissionNames(role).Contains(permission, StringComparer.OrdinalIgnoreCase))
        {
            role.RoleClaims.Add(RoleClaim.Create(permission));

            return (await roleManager.UpdateAsync(role)).Succeeded;
        }

        return true;
    }
}
