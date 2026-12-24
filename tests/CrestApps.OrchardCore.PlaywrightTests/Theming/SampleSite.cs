using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Theming;

namespace CrestApps.OrchardCore.PlaywrightTests.Theming;

/// <summary>
/// A small public site in the CrestApps theme: a main menu and a home page that shows the Bootstrap components a
/// module's front-end views are made of, so a journey reviews them all in the site's color scheme.
/// </summary>
internal static class SampleSite
{
    public static readonly string[] Features =
    [
        ThemingConstants.CrestAppsThemeId,
        "OrchardCore.Alias",
        "OrchardCore.Autoroute",
        "OrchardCore.Contents",
        "OrchardCore.ContentTypes",
        "OrchardCore.HomeRoute",
        "OrchardCore.Html",
        "OrchardCore.Menu",
        "OrchardCore.Title",
    ];

    private const string Home = """
        <div class="p-4 p-md-5 mb-4 rounded-3 text-bg-primary">
            <h1>Find your next trail</h1>
            <p class="lead mb-0">Guided hikes for every level, all year round.</p>
        </div>
        <p>Read <a href="#guides">about our guides</a>. <span class="text-body-secondary">Tours leave every morning.</span></p>
        <div class="row g-3 mb-4">
            <div class="col-md-4"><div class="card h-100"><div class="card-body"><h2 class="h5 card-title">Forest loop</h2><p class="card-text">Two hours among old oaks.</p><a href="#book" class="btn btn-primary">Book</a></div></div></div>
            <div class="col-md-4"><div class="card h-100"><div class="card-body"><h2 class="h5 card-title">Lake shore</h2><p class="card-text">A flat walk with a picnic.</p><a href="#lake" class="btn btn-outline-primary">Details</a></div></div></div>
            <div class="col-md-4"><div class="card h-100"><div class="card-body"><h2 class="h5 card-title">Summit day</h2><p class="card-text">For people used to long climbs.</p><a href="#summit" class="btn btn-secondary">Details</a></div></div></div>
        </div>
        <p><span class="text-primary">New</span> <span class="text-secondary">Old</span> <span class="text-success">Open</span> <span class="text-danger">Full</span> <span class="text-warning">Few left</span> <span class="text-info">Guided</span> <code>TRAIL10</code></p>
        <p class="p-3 rounded bg-dark text-white">Tonight: <span class="text-danger">storm</span>, <span class="text-warning">wind</span>, <span class="text-body-secondary">cold</span>.</p>
        <p><button type="button" class="btn btn-outline-secondary">Share</button> <button type="button" class="btn btn-outline-danger">Cancel</button> <button type="button" class="btn btn-outline-success">Confirm</button></p>
        <div class="alert alert-primary" role="status">Bring water and good shoes.</div>
        <div class="row g-4">
            <div class="col-md-6" id="book">
                <h2 class="h4">Ask a question</h2>
                <div class="mb-3"><label class="form-label" for="email">Email</label><input class="form-control" id="email" type="email" autocomplete="email"></div>
                <div class="mb-3"><label class="form-label" for="tour">Tour</label><select class="form-select" id="tour"><option>Forest loop</option><option>Lake shore</option></select></div>
                <div class="form-check mb-3"><input class="form-check-input" id="news" type="checkbox" checked><label class="form-check-label" for="news">Send me news</label></div>
            </div>
            <div class="col-md-6" id="guides">
                <h2 class="h4">Our guides</h2>
                <div class="list-group"><a href="#ana" class="list-group-item list-group-item-action active" aria-current="true">Ana</a><a href="#ben" class="list-group-item list-group-item-action">Ben</a></div>
                <table class="table table-striped mt-3"><thead><tr><th scope="col">Day</th><th scope="col">Tour</th></tr></thead><tbody><tr><td>Monday</td><td><span class="text-danger">Forest loop</span></td></tr><tr><td>Tuesday</td><td>Lake shore</td></tr></tbody></table>
            </div>
        </div>
        """;

    public static JsonObject CreateRecipe()
        => new()
        {
            ["name"] = "SampleSite",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "Themes", ["Site"] = ThemingConstants.CrestAppsThemeId },
                new JsonObject { ["name"] = "Settings", ["SiteName"] = "Contoso Outdoors", ["LoginSettings"] = new JsonObject { ["UseSiteTheme"] = true } },
                JsonNode.Parse("""
                    {
                      "name": "ContentDefinition",
                      "ContentTypes": [{
                        "Name": "Page", "DisplayName": "Page", "Settings": {},
                        "ContentTypePartDefinitionRecords": [
                          { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": { "AutoroutePartSettings": { "ShowHomepageOption": true } } },
                          { "PartName": "HtmlBodyPart", "Name": "HtmlBodyPart", "Settings": { "HtmlBodyPartSettings": { "SanitizeHtml": false } } }
                        ]
                      }],
                      "ContentParts": []
                    }
                    """),
                new JsonObject
                {
                    ["name"] = "Content",
                    ["data"] = new JsonArray(
                        Item("Page", "Home", new()
                        {
                            ["AutoroutePart"] = new JsonObject { ["Path"] = "home", ["SetHomepage"] = true },
                            ["HtmlBodyPart"] = new JsonObject { ["Html"] = Home },
                        }),
                        Item("Menu", "Main menu", new()
                        {
                            ["TitlePart"] = new JsonObject { ["Title"] = "Main menu" },
                            ["AliasPart"] = new JsonObject { ["Alias"] = "main-menu" },
                            ["MenuPart"] = new JsonObject(),
                            ["MenuItemsListPart"] = new JsonObject { ["MenuItems"] = new JsonArray(Link("Home", "~/"), Link("Tours", "~/home", Link("Lake shore", "~/home#lake"))) },
                        })),
                }),
        };

    private static JsonObject Item(string type, string text, JsonObject item)
    {
        item["ContentItemId"] = Id();
        item["ContentItemVersionId"] = Id();
        item["ContentType"] = type;
        item["DisplayText"] = text;
        item["Latest"] = true;
        item["Published"] = true;

        return item;
    }

    private static JsonObject Link(string text, string url, params JsonNode[] children)
        => new()
        {
            ["ContentItemId"] = Id(),
            ["ContentType"] = "LinkMenuItem",
            ["DisplayText"] = text,
            ["LinkMenuItemPart"] = new JsonObject { ["Url"] = url, ["Target"] = string.Empty },
            ["MenuItemsListPart"] = new JsonObject { ["MenuItems"] = new JsonArray(children) },
        };

    private static string Id()
        => Guid.NewGuid().ToString("N")[..26];
}
