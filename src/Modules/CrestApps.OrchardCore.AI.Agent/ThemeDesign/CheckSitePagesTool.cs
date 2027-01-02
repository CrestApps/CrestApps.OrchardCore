using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Autoroute;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Menus;
using CrestApps.OrchardCore.AI.Agent.Search;
using CrestApps.OrchardCore.AI.Agent.SiteBuilding;
using CrestApps.OrchardCore.Core.Contents;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Autoroute.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.ContentManagement.Routing;
using OrchardCore.Contents;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Search.Models;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Renders the home page and pages of every content type with an address, drafts included, and lists what is wrong with
/// each, so the AI reports a site as done only after it saw every kind of page.
/// </summary>
public sealed class CheckSitePagesTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "checkSitePages";

    // The pages one call renders, and the ones it renders of one content type.
    private const int MaxPages = 20;

    private const int MaxPagesOfType = 5;

    // The addresses one call requests to see that they answer, and how many at the same time.
    private const int MaxLinks = 80;

    private const int LinksAtOnce = 4;

    // The widgets in zones one call reads.
    private const int MaxWidgets = 100;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemIds": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The IDs of the content items to check, to look again at pages you fixed or at ones an earlier call left out. Leave it out to check the home page and pages of every content type."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Checks the whole site before you say it is done: renders the home page and pages of every content type that has pages, drafts included, as the user sees them with the profile they preview, and lists what is wrong with each. It finds pages that don't answer, parts the old theme still draws, placeholder text, links and images that lead nowhere, forms that don't work, HTML tags visitors read, text the banner and the content both have, a stylesheet that makes pages scroll sideways, empty lists, empty pages and ones with only a title, items of this chat that no page shows, a home page that shows samples in place of them or doesn't say what the site is, a missing menu or heading, a menu that can't open on phones or that has the same item twice, a starter design without the address, hours, phone, e-mail or currency sign the user wrote, an e-mail address that was only given for a form's messages, and menus whose changes don't show yet. It reads the markup and can't see colors, so check contrast in the stylesheet yourself. Fix what it lists, and call it again until nothing is left.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!AgentToolArguments.TryReadStrings(arguments, "contentItemIds", out var contentItemIds))
        {
            return "contentItemIds must be a list of content item IDs.";
        }

        var site = await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync();
        var homeContentItemId = HomeRouteContent.GetContentItemId(site, services.GetRequiredService<IOptions<AutorouteOptions>>().Value);
        var definitions = (await services.GetRequiredService<IContentDefinitionManager>().ListTypeDefinitionsAsync()).ToArray();
        var hasChoice = contentItemIds is { Count: > 0 };
        var siteProblems = new List<string>();
        var (pages, leftOut) = hasChoice
            ? (await FindAsync(services, contentItemIds, homeContentItemId), [])
            : await FindAllAsync(services, definitions, homeContentItemId);

        if (hasChoice && pages.Count == 0)
        {
            return "None of these content items exists, or the user may not see them.";
        }

        var profile = await GetProfileManager(services).GetCurrentAsync(cancellationToken);

        if (!hasChoice)
        {
            siteProblems.AddRange(await FindSiteProblemsAsync(services, site, definitions, profile));
        }

        var isNewTheme = await IsNewThemeAsync(services, profile);
        var privateEmails = WrittenDetails.FindPrivateEmails(await ChatUserWords.ReadAsync(services));
        var prefix = services.GetRequiredService<IHttpContextAccessor>().HttpContext?.Request.PathBase.Value ?? string.Empty;
        var year = services.GetRequiredService<IClock>().UtcNow.Year;
        var adminPrefix = services.GetRequiredService<IOptions<AdminOptions>>().Value.AdminUrlPrefix;
        var previewer = services.GetRequiredService<IThemePagePreviewer>();
        var drawnByTheme = new SortedDictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        string shownProfile = null;

        await SaveBeforeRequestAsync(services, cancellationToken);

        foreach (var page in pages)
        {
            var (preview, isRendered) = await RenderAsync(previewer, page, cancellationToken);

            if (!isRendered)
            {
                continue;
            }

            if (preview is null)
            {
                return "The pages can't be rendered: the user must be signed in.";
            }

            var review = SitePageReview.Review(preview, prefix, page.IsHome, year, adminPrefix, isNewTheme);

            page.StatusCode = preview.StatusCode;
            page.Links = review.Links;
            page.Problems.AddRange(review.Problems);
            shownProfile = preview.Profile;
            page.Text = WrittenDetails.ReadPage(preview.BodyMarkup);
            page.Problems.AddRange(FindContentProblems(page, profile, privateEmails));

            if (profile is not null && !(preview.IsPreview && preview.Profile == profile.Name))
            {
                return $"The site shows the profile '{preview.Profile}', and you work on '{profile.Name}'. Call setThemeDesignPreview to show it to the user, then check the pages again.";
            }

            if (isNewTheme)
            {
                ReviewNewTheme(page, preview, FindTemplatesToReplace(services, profile, preview), drawnByTheme);
            }
        }

        IReadOnlyList<string> withoutDetails = [];
        var work = await SiteWorkReview.ReadAsync(services, cancellationToken);

        if (!hasChoice)
        {
            siteProblems.AddRange(FindPagesWithoutLinks(pages));
            siteProblems.AddRange(FindItemsNowhere(work, pages, profile));

            if (work.FindWrongSections(profile?.StarterDesign?.Settings?.Sections) is { } sectionProblem)
            {
                siteProblems.Add(sectionProblem);
            }

            var (detailProblems, empty) = await FindDesignDetailsAsync(services, definitions, profile, pages, privateEmails);

            siteProblems.AddRange(detailProblems);
            withoutDetails = empty;
        }

        if (LinksToMissingSearch(site, pages))
        {
            siteProblems.Add($"The site links to {SetUpSiteSearchTool.SearchPath}, and its search is not set up, so nobody finds anything there. Set it up with setUpSiteSearch, which the search agent has.");
        }

        await CheckLinksAsync(previewer, services.GetRequiredService<IContentManager>(), pages, cancellationToken);

        // The header and the footer are on every page, so what is wrong there is said once.
        var onEveryPage = pages.Count > 1
            ? pages.Select(page => page.Problems.AsEnumerable()).Aggregate((common, problems) => common.Intersect(problems, StringComparer.Ordinal)).ToArray()
            : [];

        foreach (var page in pages)
        {
            page.Problems.RemoveAll(onEveryPage.Contains);
        }

        var count = siteProblems.Count + onEveryPage.Length + pages.Sum(page => page.Problems.Count) + drawnByTheme.Count;

        return Serialize(new
        {
            result = count == 0
                ? $"Nothing is wrong in the markup of the {pages.Count} page(s) that were checked."
                : $"{count} thing(s) to fix. Fix them and check again before you tell the user that the site is done. Tell the user about what you can't fix.",
            profile = shownProfile,
            reviewUrl = profile is null ? null : GetReviewUrl(services, profile.ProfileId),
            site = NullIfEmpty(siteProblems),
            onEveryPage = NullIfEmpty(onEveryPage),
            stillDrawnByTheTheme = drawnByTheme.Count == 0
                ? null
                : new
                {
                    templates = drawnByTheme.Select(template => new { template = template.Key, onPagesOf = template.Value }),
                    note = "The new Layout leaves out the stylesheets of the theme, so what these templates draw has no styling of its own, such as a banner with dark text on a dark background. Replace the ones that show content under exactly these names. The ones of a module, such as a form field, only need rules in your stylesheet.",
                },
            pages = pages.Select(page => new
            {
                path = page.Path,
                page.Title,
                page.ContentType,
                page.ContentItemId,
                page.State,
                page.StatusCode,
                problems = NullIfEmpty(page.Problems),
            }),
            notChecked = NullIfEmpty(leftOut),
            designWithout = withoutDetails.Count == 0
                ? null
                : $"The design shows no {string.Join(", ", withoutDetails)}. That is right when the user gave none. Compare it with what the user wrote, and have what they gave set with {ApplyStarterDesignTool.TheName}. Never make one up.",
            typesWithoutPages = hasChoice ? null : NullIfEmpty(await FindTypesWithoutPagesAsync(services, definitions, work)),
        });
    }

    // What is wrong with the site itself, before any page is read.
    private static async Task<IReadOnlyList<string>> FindSiteProblemsAsync(IServiceProvider services, ISite site, ContentTypeDefinition[] definitions, ThemeProfile profile)
    {
        var problems = new List<string>();

        if (site.HomeRoute is null || site.HomeRoute.Count == 0)
        {
            problems.Add("The site has no home page. Set one with setHomepage.");
        }

        problems.AddRange(await FindMenuProblemsAsync(services, definitions));
        problems.AddRange(await FindWidgetsWithLeftoversAsync(services, definitions, profile));
        problems.AddRange(FindStylesheetProblems(profile));

        return problems;
    }

    // The search page answers without an index too, with nothing but a notice that none is configured.
    private static bool LinksToMissingSearch(ISite site, List<SitePage> pages)
        => pages.Exists(page => page.Links.Any(link => string.Equals(link.Path, SetUpSiteSearchTool.SearchPath, StringComparison.OrdinalIgnoreCase))) &&
            !(site.TryGet<SearchSettings>(out var searchSettings) && !string.IsNullOrEmpty(searchSettings.DefaultIndexProfileName));

    private static IEnumerable<string> FindStylesheetProblems(ThemeProfile profile)
        => (profile?.Items ?? [])
            .Where(item => item.Kind == ThemeProfileItemKinds.Stylesheet && !item.Hidden && item.Resource is { Target: not SiteResourceTarget.Admin })
            .Select(item => (item.Name, Selector: ThemeTemplateReview.FindSidewaysScroll(item.Resource.Content)))
            .Where(item => item.Selector is not null)
            .Select(item => ThemeTemplateReview.DescribeSidewaysScroll(item.Name, item.Selector));

    private static IEnumerable<string> FindContentProblems(SitePage page, ThemeProfile profile, IReadOnlyCollection<string> privateEmails)
    {
        if (WrittenDetails.FindEmail(page.Text, privateEmails) is { } email)
        {
            yield return $"Visitors read {email}, which the user gave only for the messages of a form. Take it out of the page, and of the values of the design. The form works without it on the page. Tell the user that it was taken out, in case visitors should have it.";
        }

        // A template made for the type can draw what the item itself doesn't have.
        if (page.HasOnlyTitle && !page.IsHome && !HasTemplateOf(profile, page.ContentType))
        {
            yield return $"The page shows only its title. {SiteWorkReview.HowToFill}";
        }
    }

    // A page that can't be requested gets a problem and is not reviewed.
    private static async Task<(ThemePagePreview Preview, bool IsRendered)> RenderAsync(IThemePagePreviewer previewer, SitePage page, CancellationToken cancellationToken)
    {
        try
        {
            return (await previewer.RenderAsync(page.Path, cancellationToken), true);
        }
        catch (HttpRequestException ex)
        {
            page.Problems.Add($"The page could not be requested: {ex.Message}");

            return (null, false);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            page.Problems.Add("The page took too long to render.");

            return (null, false);
        }
    }

    private static void ReviewNewTheme(SitePage page, ThemePagePreview preview, IEnumerable<(string Name, string Source)> templatesToReplace, SortedDictionary<string, SortedSet<string>> drawnByTheme)
    {
        foreach (var template in ThemeTemplateReview.GetDrawnByTheme(templatesToReplace))
        {
            if (!drawnByTheme.TryGetValue(template, out var contentTypes))
            {
                drawnByTheme.Add(template, contentTypes = []);
            }

            contentTypes.Add(page.ContentType ?? "Home page");
        }

        var bytes = preview.StylesheetSizes.Where(stylesheet => stylesheet.IsSiteResource).Sum(stylesheet => stylesheet.Bytes ?? 0);

        if (page.StatusCode < 400 && bytes < ThemeTemplateReview.MinNewThemeStylesheetBytes)
        {
            page.Problems.Add($"The site's own stylesheets on this page add up to {bytes:N0} bytes, too little to style a new theme.");
        }
    }

    // The agent that makes the design only knows what it was told, so the design is compared with the person's own words and with
    // the pages. What the items of a list say is left out, on the page of the list too: the phone number of a speaker is not the
    // one of the site.
    private static async Task<(IReadOnlyList<string> Problems, IReadOnlyList<string> Empty)> FindDesignDetailsAsync(IServiceProvider services, ContentTypeDefinition[] definitions, ThemeProfile profile, List<SitePage> pages, IReadOnlyCollection<string> privateEmails)
    {
        var manager = services.GetService<IThemeStarterDesignManager>();

        if (profile?.StarterDesign is not { } starter || manager is null || await manager.FindAsync(starter.Name) is not { } design)
        {
            return ([], []);
        }

        var details = await StarterDesignDetails.ReadAsync(services, manager, design);
        var onPages = pages.Where(page => page.Text is not null).Select(page => (Page: page, Details: WrittenDetails.FindContactDetails([page.Text]))).ToArray();

        // A layout someone changed by hand can show a detail without the value.
        var shown = details.Contact.Where(name => onPages.Length > 1 && onPages.All(page => page.Details.ContainsKey(name))).ToArray();
        var lists = definitions.Where(definition => definition.Parts.Any(part => part.PartDefinition.Name == "ListPart")).Select(definition => definition.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ofItems = onPages.Where(page => page.Page.IsInList).SelectMany(page => page.Details.Values).ToHashSet(StringComparer.Ordinal);
        var said = onPages
            .Where(page => !page.Page.IsInList && !lists.Contains(page.Page.ContentType ?? string.Empty))
            .SelectMany(page => page.Details.Where(detail => !ofItems.Contains(detail.Value) && WrittenDetails.FindEmail(detail.Value, privateEmails) is null).Select(detail => (detail.Key, Value: $"\"{detail.Value}\" on the page '{page.Page.Title}'")))
            .DistinctBy(detail => detail.Key)
            .ToDictionary(detail => detail.Key, detail => detail.Value, StringComparer.OrdinalIgnoreCase);
        var values = new Dictionary<string, string>(starter.Settings?.Values ?? [], StringComparer.OrdinalIgnoreCase);

        foreach (var name in shown)
        {
            values[name] = "shown";
        }

        return (details.FindProblems(values, said), details.FindEmpty(values).Where(name => details.FindWritten(name) is null && !said.ContainsKey(name)).ToArray());
    }

    private static IReadOnlyList<T> NullIfEmpty<T>(IReadOnlyList<T> values)
        => values is { Count: > 0 } ? values : null;

    private static async Task<(List<SitePage> Pages, List<string> LeftOut)> FindAllAsync(IServiceProvider services, ContentTypeDefinition[] definitions, string homeContentItemId)
    {
        var session = services.GetRequiredService<YSession>();
        var contentManager = services.GetRequiredService<IContentManager>();
        var found = new List<(string Type, int Total, List<SitePage> Pages)>();

        foreach (var definition in definitions.Where(ContentItemVisibility.HasPage).OrderBy(definition => definition.Name, StringComparer.Ordinal))
        {
            var query = session
                .Query<ContentItem, ContentItemIndex>(index => index.ContentType == definition.Name && index.Latest)
                .OrderByDescending(index => index.ModifiedUtc);
            var pages = new List<SitePage>();

            foreach (var contentItem in await query.Take(MaxPagesOfType).ListAsync(contentManager))
            {
                if (contentItem.ContentItemId != homeContentItemId && await CreateAsync(services, contentItem, homeContentItemId) is { } page)
                {
                    pages.Add(page);
                }
            }

            found.Add((definition.Name, await query.CountAsync(), pages));
        }

        // The home page can be something else than a content item, and then has its path only.
        var home = homeContentItemId is null ? null : await contentManager.GetAsync(homeContentItemId, VersionOptions.Latest);
        var chosen = new List<SitePage>
        {
            (home is null ? null : await CreateAsync(services, home, homeContentItemId)) ?? new SitePage { Path = "/", IsHome = true },
        };

        // Each content type gets a page before any gets its second one.
        for (var i = 0; i < MaxPagesOfType; i++)
        {
            chosen.AddRange(found.Where(type => type.Pages.Count > i).Select(type => type.Pages[i]).Take(MaxPages - chosen.Count));
        }

        var leftOut = found
            .Select(type => (type.Type, Left: type.Total - chosen.Count(page => page.ContentType == type.Type)))
            .Where(type => type.Left > 0)
            .Select(type => $"{type.Left} more of '{type.Type}'")
            .ToList();

        return (chosen, leftOut);
    }

    private static async Task<List<SitePage>> FindAsync(IServiceProvider services, IEnumerable<string> contentItemIds, string homeContentItemId)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var pages = new List<SitePage>();

        foreach (var contentItemId in contentItemIds.Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxPages))
        {
            if (await contentManager.GetAsync(contentItemId, VersionOptions.Latest) is { } contentItem &&
                await CreateAsync(services, contentItem, homeContentItemId) is { } page)
            {
                pages.Add(page);
            }
        }

        return pages;
    }

    private static async Task<SitePage> CreateAsync(IServiceProvider services, ContentItem contentItem, string homeContentItemId)
    {
        var user = AIToolCallerPrincipal.Get(services);

        if (user is null ||
            !await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, contentItem.Published ? CommonPermissions.ViewContent : CommonPermissions.PreviewContent, contentItem))
        {
            return null;
        }

        var isHome = contentItem.ContentItemId == homeContentItemId;
        var definition = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(contentItem.ContentType);
        var route = contentItem.TryGet<AutoroutePart>(out var part) && !part.Disabled && !string.IsNullOrEmpty(part.Path) ? "/" + part.Path.TrimStart('/') : null;

        return new SitePage
        {
            ContentItemId = contentItem.ContentItemId,
            ContentType = contentItem.ContentType,
            Title = contentItem.DisplayText,
            IsHome = isHome,
            IsInList = ((JsonObject)contentItem.Content)["ContainedPart"] is not null,
            HasOnlyTitle = definition is not null && ContentItemVisibility.HasOnlyTitle(contentItem, definition),
            Route = isHome ? "/" : route,
            State = contentItem.Published
                ? "published"
                : contentItem.CreatedUtc is not null && await services.GetRequiredService<IContentManager>().GetAsync(contentItem.ContentItemId) is not null
                    ? "draft; visitors still see the version published before"
                    : "draft; visitors can't open it until it is published",
            Path = !contentItem.Published ? ContentItemPreviewLink.GetPath(contentItem.ContentItemId)
                : isHome ? "/"
                : route ?? $"/Contents/ContentItems/{Uri.EscapeDataString(contentItem.ContentItemId)}",
        };
    }

    // The preview shows the draft, so nothing on the page tells that visitors don't have the new links. An item of the old
    // site next to the new one of the same name is only told apart here too: each of the two can lead to a page.
    private static async Task<IReadOnlyList<string>> FindMenuProblemsAsync(IServiceProvider services, ContentTypeDefinition[] definitions)
    {
        var menuTypes = definitions
            .Where(definition => definition.Parts.Any(part => part.PartDefinition.Name is "MenuPart" or "MenuItemsListPart"))
            .Select(definition => definition.Name)
            .ToArray();

        if (menuTypes.Length == 0)
        {
            return [];
        }

        var menus = await services.GetRequiredService<YSession>()
            .Query<ContentItem, ContentItemIndex>(index => index.ContentType.IsIn(menuTypes) && index.Latest)
            .ListAsync();
        var contentManager = services.GetRequiredService<IContentManager>();
        var problems = new List<string>();

        foreach (var menu in menus.Where(menu => !string.IsNullOrEmpty(menu.DisplayText)))
        {
            problems.AddRange(FindRepeatedItems((JsonObject)menu.Content)
                .Select(items => $"The menu '{menu.DisplayText}' ({menu.ContentItemId}) has more than one item named '{items.Title}' next to each other: {string.Join(", ", items.Ids)}. Keep the one that leads to the page of the new site, and delete the others with deleteMenuItem."));

            if (menu.Published)
            {
                continue;
            }

            problems.Add($"The menu '{menu.DisplayText}' ({menu.ContentItemId}) " + (await contentManager.GetAsync(menu.ContentItemId) is null
                ? "isn't published. Only the preview shows it. Visitors get no menu until it is published."
                : "has changes that aren't published. The preview shows them with your profile. Visitors get the published menu, without its new links, until it is published."));
        }

        return problems;
    }

    private static IEnumerable<(string Title, string[] Ids)> FindRepeatedItems(JsonObject owner)
    {
        if ((owner["MenuItemsListPart"] as JsonObject)?["MenuItems"] is not JsonArray items)
        {
            return [];
        }

        var entries = items.OfType<JsonObject>().ToArray();

        return entries
            .Where(item => MenuContent.ShowsTitle(item) && !string.IsNullOrWhiteSpace(item[nameof(ContentItem.DisplayText)]?.ToString()))
            .GroupBy(item => item[nameof(ContentItem.DisplayText)].ToString().Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Skip(1).Any())
            .Select(group => (group.Key, group.Select(item => item[nameof(ContentItem.ContentItemId)]?.ToString()).ToArray()))
            .Concat(entries.SelectMany(FindRepeatedItems));
    }

    // One template draws every widget of a zone, so it has to name all of the ones to leave out.
    private static string DescribeLeavingOut(string zone, IEnumerable<string> widgetIds, ThemeProfile profile)
    {
        var template = $"Widget_Wrapper__Zone__{zone}";
        var condition = string.Join(" or ", widgetIds.Select(id => $"Model.Widget.ContentItemId == \"{id}\""));

        return profile?.Items.Any(item => item.Kind == ThemeProfileItemKinds.SiteTemplate && !item.Hidden && string.Equals(item.Name, template, StringComparison.OrdinalIgnoreCase)) == true
            ? $"add {condition} to the condition of your template {template}, and keep the IDs it has"
            : $"save the template {template} with {{% unless {condition} %}}{{{{ Model.Content | shape_render }}}}{{% endunless %}}";
    }

    // The footer that comes with a theme is often a widget in a zone. Its text looks like a part of the layout, and only a
    // template for its zone takes it out.
    private static async Task<IReadOnlyList<string>> FindWidgetsWithLeftoversAsync(IServiceProvider services, ContentTypeDefinition[] definitions, ThemeProfile profile)
    {
        var widgetTypes = definitions
            .Where(definition => string.Equals(definition.GetStereotype(), "Widget", StringComparison.OrdinalIgnoreCase))
            .Select(definition => definition.Name)
            .ToArray();
        var user = AIToolCallerPrincipal.Get(services);

        if (widgetTypes.Length == 0 || user is null)
        {
            return [];
        }

        var authorizationService = services.GetRequiredService<IAuthorizationService>();
        var contentManager = services.GetRequiredService<IContentManager>();
        var year = services.GetRequiredService<IClock>().UtcNow.Year;
        var problems = new List<string>();
        var found = new List<(ContentItem Widget, IReadOnlyList<string> Leftovers, bool IsCorrected, string Zone)>();

        // Only a widget in a zone is an item of its own; the ones on a page are stored in the page.
        var widgets = await services.GetRequiredService<YSession>()
            .Query<ContentItem, ContentItemIndex>(index => index.ContentType.IsIn(widgetTypes) && index.Published)
            .OrderBy(index => index.ContentItemId)
            .Take(MaxWidgets + 1)
            .ListAsync(contentManager);

        foreach (var widget in widgets.Take(MaxWidgets))
        {
            var leftovers = SitePageReview.FindLeftovers(ReadMarkup(widget), year);

            // A design that names the widget decides about it, and the pages show how. One whose layout has no such zone shows
            // none of its widgets.
            if (leftovers.Count == 0 ||
                !HasZone(profile, GetZone(widget)) ||
                profile?.Items.Any(item => item.Kind == ThemeProfileItemKinds.SiteTemplate && !item.Hidden && item.Content?.Contains(widget.ContentItemId, StringComparison.Ordinal) == true) == true || !await authorizationService.AuthorizeAsync(user, CommonPermissions.ViewContent, widget))
            {
                continue;
            }

            var isCorrected = !widget.Latest &&
                await contentManager.GetAsync(widget.ContentItemId, VersionOptions.Latest) is { } draft &&
                SitePageReview.FindLeftovers(ReadMarkup(draft), year).Count == 0;

            found.Add((widget, leftovers, isCorrected, GetZone(widget)));
        }

        foreach (var (widget, leftovers, isCorrected, zone) in found)
        {
            var name = string.IsNullOrEmpty(widget.DisplayText) ? widget.ContentType : widget.DisplayText;

            problems.Add($"The widget '{name}' ({widget.ContentItemId}, a {widget.ContentType}) shows on every page its layer covers: {string.Join(" ", leftovers)} " + (isCorrected
                ? "Its draft is corrected. The site and the preview show it once the draft is published."
                : string.IsNullOrEmpty(zone)
                    ? "Change or unpublish the widget."
                    : $"When the design has its own text there, such as a footer, leave the widget out of it: {DescribeLeavingOut(zone, found.Where(other => !other.IsCorrected && other.Zone == zone).Select(other => other.Widget.ContentItemId), profile)}. Visitors keep the widget until the design is published. Otherwise change the text of the widget."));
        }

        if (widgets.Skip(MaxWidgets).Any())
        {
            problems.Add($"The site has more than {MaxWidgets} widgets in its zones. The texts of the others were not read.");
        }

        return problems;
    }

    private static string GetZone(ContentItem widget)
        => ((JsonObject)widget.Content)["LayerMetadata"] is JsonObject layer ? layer["Zone"]?.ToString() : null;

    // The theme's own layout is taken to have every zone. The body of the page is the Content zone.
    private static bool HasZone(ThemeProfile profile, string zone)
        => string.IsNullOrEmpty(zone) ||
            zone.Equals("Content", StringComparison.OrdinalIgnoreCase) ||
            new ThemeProfileContent(profile?.Items).FindTemplate(ThemeDesignScope.Site, "Layout") is not { Hidden: false } layout ||
            ThemeLayoutZones.IsNamedIn(layout.Content, zone);

    // The markup a widget holds, whichever of its fields it is in.
    private static string ReadMarkup(ContentItem contentItem)
        => string.Join('\n', ReadTexts((JsonObject)contentItem.Content));

    private static IEnumerable<string> ReadTexts(JsonNode node)
        => node switch
        {
            JsonObject values => values.SelectMany(value => ReadTexts(value.Value)),
            JsonArray items => items.SelectMany(ReadTexts),
            JsonValue value when value.TryGetValue<string>(out var text) => [text],
            _ => [],
        };

    // A page nobody links to is there and never found, such as one that is missing from the menu.
    private static IEnumerable<string> FindPagesWithoutLinks(List<SitePage> pages)
    {
        var linked = pages
            .SelectMany(page => page.Links.Where(link => !string.Equals(link.Path, page.Route, StringComparison.OrdinalIgnoreCase)))
            .Select(link => link.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var alone = pages
            .Where(page => !page.IsHome && page.Route is not null && !linked.Contains(page.Route))
            .Select(page => $"'{page.Title}' ({page.Route})")
            .ToArray();

        return alone.Length == 0
            ? []
            : [$"No page that was checked links to these, so visitors don't find them: {string.Join(", ", alone)}. Add them to the menu or to a page. A menu shows new links once the menu is published."];
    }

    // Items of these show only where a page lists them, so nothing here says that they do.
    private static async Task<IReadOnlyList<string>> FindTypesWithoutPagesAsync(IServiceProvider services, ContentTypeDefinition[] definitions, SiteWorkReview review)
    {
        var session = services.GetRequiredService<YSession>();
        var types = new List<string>();

        // What was made in this chat was looked for on the pages.
        var known = review.WithoutPage.Select(type => type.Definition.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var definition in definitions.Where(definition => ContentItemVisibility.NeedsAPlace(definition) && !known.Contains(definition.Name)))
        {
            if (await session.QueryIndex<ContentItemIndex>(index => index.ContentType == definition.Name && index.Latest).CountAsync() is > 0 and var count)
            {
                var drafts = await session.QueryIndex<ContentItemIndex>(index => index.ContentType == definition.Name && index.Latest && !index.Published).CountAsync();

                types.Add(drafts == 0 ? definition.Name : $"{definition.Name} ({drafts} of {count} are drafts, which only a preview shows)");
            }
        }

        return types.Count == 0
            ? []
            : [$"Items of these types have no address, so they show only on a page that lists them. Make sure one does when visitors should see them: {string.Join(", ", types)}."];
    }

    // An item of a list can be on a page of that list that wasn't read. One that is in no list and on no page is nowhere.
    private static IEnumerable<string> FindItemsNowhere(SiteWorkReview review, List<SitePage> pages, ThemeProfile profile)
        => review.WithoutPage
            .Select(type => (type.Definition, Items: type.Items
                .Where(item => !ContentItemVisibility.IsInList(item) &&
                    !string.IsNullOrWhiteSpace(item.DisplayText) &&
                    !pages.Exists(page => page.Text?.Contains(item.DisplayText.Trim(), StringComparison.OrdinalIgnoreCase) == true))
                .ToArray()))
            .Where(type => type.Items.Length > 0)
            .Select(type => SiteWorkReview.DescribeNowhere(type.Definition, type.Items, profile?.StarterDesign is not null));

    private static bool HasTemplateOf(ThemeProfile profile, string contentType)
        => profile?.Items.Any(item => item.Kind == ThemeProfileItemKinds.SiteTemplate && !item.Hidden && string.Equals(item.Name, $"Content__{contentType}", StringComparison.OrdinalIgnoreCase)) == true;

    private static async Task CheckLinksAsync(IThemePagePreviewer previewer, IContentManager contentManager, List<SitePage> pages, CancellationToken cancellationToken)
    {
        var addresses = pages
            .SelectMany(page => page.Links)
            .DistinctBy(link => link.Address, StringComparer.OrdinalIgnoreCase)
            .Take(MaxLinks)
            .ToArray();
        var broken = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        await Parallel.ForEachAsync(addresses, new ParallelOptions { MaxDegreeOfParallelism = LinksAtOnce, CancellationToken = cancellationToken }, async (link, token) =>
        {
            if (await previewer.GetStatusAsync(link.Address, token) is { } status and >= 400)
            {
                broken[link.Address] = status;
            }
        });

        // A page that isn't published yet has its address already, but only answers there once it is.
        var drafts = pages.Where(page => page.Route is not null && page.State?.StartsWith("draft", StringComparison.Ordinal) == true)
            .GroupBy(page => page.Route, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Title, StringComparer.OrdinalIgnoreCase);

        // A draft without an address of its own is linked to by its ID, and that link answers once it is published too.
        foreach (var path in pages.SelectMany(page => page.Links).Where(link => broken.ContainsKey(link.Address)).Select(link => link.Path).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!drafts.ContainsKey(path) &&
                GetLinkedContentItemId(path) is { } contentItemId &&
                await contentManager.GetAsync(contentItemId, VersionOptions.Latest) is { Published: false } draft)
            {
                drafts.Add(path, draft.DisplayText);
            }
        }

        foreach (var page in pages)
        {
            foreach (var link in page.Links.Where(link => broken.ContainsKey(link.Address)))
            {
                page.Problems.Add(drafts.TryGetValue(link.Path, out var title)
                    ? $"The link to {link.Path} works only after '{title}' is published."
                    : $"The {(link.IsImage ? "image" : "link")} {link.Path} answers {broken[link.Address]}.");
            }
        }
    }

    // The content item a link such as /Contents/ContentItems/4abc or /Contents/ContentItems/4abc/Preview leads to.
    private static string GetLinkedContentItemId(string path)
        => path.Split('?', '#')[0].Split('/', StringSplitOptions.RemoveEmptyEntries) is [var area, var controller, var id, ..] &&
            area.Equals("Contents", StringComparison.OrdinalIgnoreCase) &&
            controller.Equals("ContentItems", StringComparison.OrdinalIgnoreCase)
                ? Uri.UnescapeDataString(id)
                : null;

    private sealed class SitePage
    {
        public string Path { get; init; }

        public string Route { get; init; }

        public string ContentItemId { get; init; }

        public string ContentType { get; init; }

        public string Title { get; init; }

        public string State { get; init; }

        public bool IsHome { get; init; }

        public bool IsInList { get; init; }

        public bool HasOnlyTitle { get; init; }

        public string Text { get; set; }

        public int? StatusCode { get; set; }

        public IReadOnlyList<SitePageLink> Links { get; set; } = [];

        public List<string> Problems { get; } = [];
    }
}
