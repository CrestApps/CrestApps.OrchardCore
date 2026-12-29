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
/// The widgets of the published profile on a site without Orchard Core's Layers: they arrive by recipe, show in the
/// layout of the theme when their conditions are met, and never take a page down.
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
            CreateWidget("Everywhere"),
            CreateWidget("Homepage only", new JsonObject { ["$type"] = "OrchardCore.Rules.Models.HomepageCondition, OrchardCore.Rules", ["Name"] = "HomepageCondition", ["ConditionId"] = "c1", ["Value"] = true }),
            CreateWidget("Other pages", new JsonObject { ["$type"] = "OrchardCore.Rules.Models.HomepageCondition, OrchardCore.Rules", ["Name"] = "HomepageCondition", ["ConditionId"] = "c2", ["Value"] = false }),
            CreateWidget("Broken script", new JsonObject { ["$type"] = "OrchardCore.Rules.Models.JavascriptCondition, OrchardCore.Rules", ["Name"] = "JavascriptCondition", ["ConditionId"] = "c3", ["Script"] = "return missing.value;" }),
            CreateWidget("Condition of another feature", new JsonObject { ["$type"] = "Gone.Condition, Gone", ["Name"] = "Gone", ["ConditionId"] = "c4" }));

        // Act
        await _host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "Profiles", ["steps"] = new JsonArray(profiles) });

        // Assert
        using var visitor = await _host.CreateClientAsync(tenant.BaseAddress, null, cancellationToken: TestContext.Current.CancellationToken);
        var home = await GetAsync(visitor, string.Empty);
        var about = await GetAsync(visitor, "about");

        Assert.Equal(["Everywhere", "Homepage only"], FindWidgets(home));
        Assert.Equal(["Everywhere", "Other pages"], FindWidgets(about));

        using var admin = await _host.CreateClientAsync(tenant.BaseAddress, TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(FindWidgets(await GetAsync(admin, "Admin")));

        // Act: export the profile, and import what was exported.
        var exported = await ExportAsync(tenant.Name);
        await _host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "Again", ["steps"] = new JsonArray(exported) });

        // Assert
        Assert.Contains("Gone.Condition, Gone", exported.ToJsonString());
        Assert.Equal(["Everywhere", "Homepage only"], FindWidgets(await GetAsync(visitor, string.Empty)));
    }

    [Fact]
    public async Task AWidgetTypeThatIsDeleted_LeavesThePagesUpWithoutTheWidget()
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        await _host.RunRecipeAsync(tenant.Name, new JsonObject { ["name"] = "Profiles", ["steps"] = new JsonArray(CreateProfiles(CreateWidget("Everywhere"))) });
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
            ThemeDesignerConstants.Features.ThemeDesigner);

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

    private static JsonObject CreateWidget(string name, params JsonNode[] conditions)
        => new()
        {
            [nameof(ThemeProfileItem.Kind)] = ThemeProfileItemKinds.Widget,
            [nameof(ThemeProfileItem.Name)] = name,
            [nameof(ThemeProfileItem.Properties)] = new JsonObject
            {
                ["Zone"] = "Footer",
                ["Rule"] = new JsonObject { ["Name"] = "Rule", ["ConditionId"] = "rule", ["Conditions"] = new JsonArray(conditions) },
                ["ContentItem"] = new JsonObject
                {
                    ["ContentItemId"] = Guid.NewGuid().ToString("N")[..26],
                    ["ContentType"] = "Notice",
                    ["HtmlBodyPart"] = new JsonObject { ["Html"] = $"<p>(({name}))</p>" },
                },
            },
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
