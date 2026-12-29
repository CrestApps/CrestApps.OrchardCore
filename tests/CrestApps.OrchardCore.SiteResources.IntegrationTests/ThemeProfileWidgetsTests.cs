using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Deployments;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.SiteResources.IntegrationTests;

/// <summary>
/// The widgets of the published profile on a site with Orchard Core's Layers Core, and so without its admin pages: they
/// arrive by recipe with the layers they are in, show in the layout of the theme next to the site's own widgets when the
/// conditions of their layer are met, and never take a page down.
/// </summary>
public sealed class ThemeProfileWidgetsTests : IClassFixture<SiteResourcesTestHost>
{
    private readonly OrchardTestHost _host;

    public ThemeProfileWidgetsTests(SiteResourcesTestHost fixture)
    {
        _host = fixture.Host;
    }

    [Fact]
    public async Task APublishedProfileFromARecipe_ShowsItsWidgetsWhereTheirConditionsAreMet()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        var profiles = CreateProfiles(
            [
                CreateLayer("Every page", CreateCondition("Boolean", "Value", true)),
                CreateLayer("Home page", CreateCondition("Homepage", "Value", true)),
                CreateLayer("Other pages", CreateCondition("Homepage", "Value", false)),
                CreateLayer("Broken script", CreateCondition("Javascript", "Script", "return missing.value;")),
                CreateLayer("No conditions"),
            ],
            CreateWidget("Everywhere", "Every page"),
            CreateWidget("Homepage only", "Home page"),
            CreateWidget("Elsewhere", "Other pages"),
            CreateWidget("Broken", "Broken script"),
            CreateWidget("Never", "No conditions"),
            CreateWidget("With the site's", "Always"),
            CreateWidget("Without a layer", "Gone"));

        // The site has a layer already, with a widget of its own in the same zone.
        await _host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "SiteLayer", ["steps"] = new JsonArray(CreateSiteLayer("Always", CreateCondition("Boolean", "Value", true)), CreateSiteWidget()) });

        // Act
        await _host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "Profiles", ["steps"] = new JsonArray(profiles) });

        // Assert
        using var visitor = await _host.CreateClientAsync(tenant.BaseAddress, null, cancellationToken: TestContext.Current.CancellationToken);
        var home = await GetAsync(visitor, string.Empty);
        var about = await GetAsync(visitor, "about");

        Assert.Equal(["Everywhere", "Homepage only", "Of the site", "With the site's"], FindWidgets(home).Order());
        Assert.Equal(["Elsewhere", "Everywhere", "Of the site", "With the site's"], FindWidgets(about).Order());

        using var admin = await _host.CreateClientAsync(tenant.BaseAddress, TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(FindWidgets(await GetAsync(admin, "Admin")));

        // Act: export the profile, and import what was exported.
        var exported = await ExportAsync(tenant.Name);
        await _host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "Again", ["steps"] = new JsonArray(exported.DeepClone()) });

        // Assert
        Assert.DoesNotContain("Of the site", exported.ToJsonString());
        Assert.Equal(["Everywhere", "Homepage only", "Of the site", "With the site's"], FindWidgets(await GetAsync(visitor, string.Empty)).Order());

        // Act: import it on a site that has none of the layers.
        var other = await CreateSiteAsync();
        await _host.RunRecipeAsync(other.Name, new JsonObject { ["name"] = "Moved", ["steps"] = new JsonArray(exported.DeepClone()) });

        // Assert
        using var otherVisitor = await _host.CreateClientAsync(other.BaseAddress, null, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(["Everywhere", "Homepage only", "With the site's"], FindWidgets(await GetAsync(otherVisitor, string.Empty)).Order());
        Assert.Equal(["Elsewhere", "Everywhere", "With the site's"], FindWidgets(await GetAsync(otherVisitor, "about")).Order());

        // Act: Orchard Core's own step changes a layer, which applies without publishing the profile.
        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Changed",
            ["steps"] = new JsonArray(CreateSiteLayer("Every page", CreateCondition("Homepage", "Value", true))),
        });

        // Assert
        Assert.Equal(["Elsewhere", "Of the site", "With the site's"], FindWidgets(await GetAsync(visitor, "about")).Order());
    }

    [Fact]
    public async Task AWidgetTypeThatIsDeleted_LeavesThePagesUpWithoutTheWidget()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        await _host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "Profiles", ["steps"] = new JsonArray(CreateProfiles([CreateLayer("Every page", CreateCondition("Boolean", "Value", true))], CreateWidget("Everywhere", "Every page"))) });
        using var visitor = await _host.CreateClientAsync(tenant.BaseAddress, null, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(FindWidgets(await GetAsync(visitor, string.Empty)));

        // Act
        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Delete",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "DeleteContentDefinition", ["ContentTypes"] = new JsonArray("Notice"), ["ContentParts"] = new JsonArray() }),
        });

        // Assert
        Assert.Empty(FindWidgets(await GetAsync(visitor, string.Empty)));
    }

    private async Task<TestTenant> CreateSiteAsync()
    {
        var tenant = await _host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            OrchardCoreFeatureIds.RecipesCore,
            "OrchardCore.Autoroute",
            "OrchardCore.Contents",
            "OrchardCore.ContentTypes",
            "OrchardCore.HomeRoute",
            "OrchardCore.Html",
            "OrchardCore.Themes",
            ThemeDesignerConstants.Features.Layers);

        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Site",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "feature", ["enable"] = new JsonArray("TheBlogTheme") },
                new JsonObject { ["name"] = "themes", ["site"] = "TheBlogTheme", ["admin"] = "TheAdmin" },
                JsonNode.Parse("""
                    {
                      "name": "ContentDefinition",
                      "ContentTypes": [
                        {
                          "Name": "Page", "DisplayName": "Page", "Settings": {},
                          "ContentTypePartDefinitionRecords": [
                            { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": { "AutoroutePartSettings": { "ShowHomepageOption": true } } }
                          ]
                        },
                        {
                          "Name": "Notice", "DisplayName": "Notice", "Settings": { "ContentTypeSettings": { "Stereotype": "Widget" } },
                          "ContentTypePartDefinitionRecords": [{ "PartName": "HtmlBodyPart", "Name": "HtmlBodyPart", "Settings": {} }]
                        }
                      ],
                      "ContentParts": []
                    }
                    """),
                new JsonObject { ["name"] = "Content", ["data"] = new JsonArray(CreatePage("home", isHomepage: true), CreatePage("about", isHomepage: false)) }),
        });

        return tenant;
    }

    private async Task<JsonObject> ExportAsync(string tenant)
    {
        var recipe = await _host.InTenantAsync(tenant, async services =>
        {
            var plan = new DeploymentPlan { Name = "Profiles", DeploymentSteps = [new AppearanceProfilesDeploymentStep { PublishOnImport = true }] };
            var result = new DeploymentPlanResult(null, new RecipeDescriptor { Name = "Profiles" });

            foreach (var source in services.GetServices<IDeploymentSource>())
            {
                await source.ProcessDeploymentStepAsync(plan.DeploymentSteps[0], result);
            }

            return result.Steps;
        });

        return (JsonObject)Assert.Single(recipe).DeepClone();
    }

    private static JsonObject CreatePage(string path, bool isHomepage)
        => new()
        {
            ["ContentItemId"] = Guid.NewGuid().ToString("N")[..26],
            ["ContentItemVersionId"] = Guid.NewGuid().ToString("N")[..26],
            ["ContentType"] = "Page",
            ["DisplayText"] = path,
            ["Latest"] = true,
            ["Published"] = true,
            ["AutoroutePart"] = new JsonObject { ["Path"] = path, ["SetHomepage"] = isHomepage },
        };

    private static JsonObject CreateProfiles(JsonNode[] layers, params JsonNode[] items)
        => new()
        {
            ["name"] = ThemeDesignerConstants.RecipeStepName,
            ["Layers"] = new JsonArray(layers),
            ["Profiles"] = new JsonArray(new JsonObject { ["Name"] = "Standard", ["Publish"] = true, ["Items"] = new JsonArray(items) }),
        };

    private static JsonObject CreateLayer(string name, params JsonNode[] conditions)
        => new()
        {
            ["Name"] = name,
            ["LayerRule"] = new JsonObject { ["Conditions"] = new JsonArray(conditions) },
        };

    private static JsonObject CreateCondition(string type, string property, JsonNode value)
        => new()
        {
            ["$type"] = $"OrchardCore.Rules.Models.{type}Condition, OrchardCore.Rules",
            ["Name"] = type + "Condition",
            [property] = value,
        };

    private static JsonObject CreateWidget(string name, string layer)
        => new()
        {
            [nameof(ThemeProfileItem.Kind)] = ThemeProfileItemKinds.Widget,
            [nameof(ThemeProfileItem.Name)] = name,
            [nameof(ThemeProfileItem.Properties)] = new JsonObject
            {
                ["Layer"] = layer,
                ["Zone"] = "Footer",
                ["ContentItem"] = new JsonObject
                {
                    ["ContentItemId"] = Guid.NewGuid().ToString("N")[..26],
                    ["ContentType"] = "Notice",
                    ["HtmlBodyPart"] = new JsonObject { ["Html"] = $"<p>(({name}))</p>" },
                },
            },
        };

    // Orchard Core's own step, which adds a layer or replaces the one by the same name.
    private static JsonObject CreateSiteLayer(string name, JsonNode condition)
        => new()
        {
            ["name"] = "Layers",
            ["Layers"] = new JsonArray(CreateLayer(name, condition)),
        };

    private static JsonObject CreateSiteWidget()
        => new()
        {
            ["name"] = "Content",
            ["data"] = new JsonArray(new JsonObject
            {
                ["ContentItemId"] = Guid.NewGuid().ToString("N")[..26],
                ["ContentItemVersionId"] = Guid.NewGuid().ToString("N")[..26],
                ["ContentType"] = "Notice",
                ["DisplayText"] = "Of the site",
                ["Latest"] = true,
                ["Published"] = true,
                ["LayerMetadata"] = new JsonObject { ["Layer"] = "Always", ["Zone"] = "Footer", ["Position"] = 5 },
                ["HtmlBodyPart"] = new JsonObject { ["Html"] = "<p>((Of the site))</p>" },
            }),
        };

    private static string[] FindWidgets(string page)
        => [.. page.Split("((").Skip(1).Select(part => part[..part.IndexOf("))", StringComparison.Ordinal)])];

    private static async Task<string> GetAsync(HttpClient client, string address)
    {
        using var response = await client.GetAsync(address, TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode, $"'{address}' answered {(int)response.StatusCode}.");

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }
}
