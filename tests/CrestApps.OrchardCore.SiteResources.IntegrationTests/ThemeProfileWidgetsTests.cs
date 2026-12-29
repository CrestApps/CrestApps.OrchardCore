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
/// The layers and widgets of the published profile on a site with Orchard Core's Layers Core, and so without its admin
/// pages: they arrive by recipe, show in the layout of the theme next to those of the site's own layers when the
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
            CreateLayer("Every page", CreateCondition("Boolean", "Value", true)),
            CreateLayer("Home page", CreateCondition("Homepage", "Value", true)),
            CreateLayer("Other pages", CreateCondition("Homepage", "Value", false)),
            CreateLayer("Broken script", CreateCondition("Javascript", "Script", "return missing.value;")),
            CreateLayer("No conditions"),
            CreateWidget("Everywhere", "Every page"),
            CreateWidget("Homepage only", "Home page"),
            CreateWidget("Elsewhere", "Other pages"),
            CreateWidget("Broken", "Broken script"),
            CreateWidget("Never", "No conditions"));

        // The site has a layer of its own, with a widget in the same zone.
        await _host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "SiteLayer", ["steps"] = new JsonArray(CreateSiteLayer(), CreateSiteWidget()) });

        // Act
        await _host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "Profiles", ["steps"] = new JsonArray(profiles) });

        // Assert
        using var visitor = await _host.CreateClientAsync(tenant.BaseAddress, null, cancellationToken: TestContext.Current.CancellationToken);
        var home = await GetAsync(visitor, string.Empty);
        var about = await GetAsync(visitor, "about");

        Assert.Equal(["Everywhere", "Homepage only", "Of the site"], FindWidgets(home).Order());
        Assert.Equal(["Elsewhere", "Everywhere", "Of the site"], FindWidgets(about).Order());

        using var admin = await _host.CreateClientAsync(tenant.BaseAddress, TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(FindWidgets(await GetAsync(admin, "Admin")));

        // Act: export the profile, and import what was exported.
        var exported = await ExportAsync(tenant.Name);
        await _host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "Again", ["steps"] = new JsonArray(exported) });

        // Assert
        Assert.DoesNotContain("Of the site", exported.ToJsonString());
        Assert.Equal(["Everywhere", "Homepage only", "Of the site"], FindWidgets(await GetAsync(visitor, string.Empty)).Order());
    }

    [Fact]
    public async Task AWidgetTypeThatIsDeleted_LeavesThePagesUpWithoutTheWidget()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        await _host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "Profiles", ["steps"] = new JsonArray(CreateProfiles(CreateLayer("Every page", CreateCondition("Boolean", "Value", true)), CreateWidget("Everywhere", "Every page"))) });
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

    private static JsonObject CreateProfiles(params JsonNode[] items)
        => new()
        {
            ["name"] = ThemeDesignerConstants.RecipeStepName,
            ["Profiles"] = new JsonArray(new JsonObject { ["Name"] = "Standard", ["Publish"] = true, ["Items"] = new JsonArray(items) }),
        };

    private static JsonObject CreateLayer(string name, params JsonNode[] conditions)
        => new()
        {
            [nameof(ThemeProfileItem.Kind)] = ThemeProfileItemKinds.Layer,
            [nameof(ThemeProfileItem.Name)] = name,
            [nameof(ThemeProfileItem.Properties)] = new JsonObject { ["LayerRule"] = new JsonObject { ["Conditions"] = new JsonArray(conditions) } },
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

    private static JsonObject CreateSiteLayer()
        => new()
        {
            ["name"] = "Layers",
            ["Layers"] = new JsonArray(new JsonObject
            {
                ["Name"] = "Always",
                ["LayerRule"] = new JsonObject { ["Conditions"] = new JsonArray(CreateCondition("Boolean", "Value", true)) },
            }),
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
