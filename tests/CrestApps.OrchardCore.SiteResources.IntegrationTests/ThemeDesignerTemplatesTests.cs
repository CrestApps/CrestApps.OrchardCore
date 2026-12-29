using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.ThemeDesigner;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Environment.Shell;
using OrchardCore.Templates.Services;

namespace CrestApps.OrchardCore.SiteResources.IntegrationTests;

/// <summary>
/// The Theme Designer depends on Orchard Core's core template features only: its pages are the one place to manage the
/// templates of a new site, and what the core features bring, recipes and deployment included, works without Orchard
/// Core's own template pages.
/// </summary>
public sealed class ThemeDesignerTemplatesTests : IClassFixture<SiteResourcesTestHost>
{
    private const string BlogTheme = "Theme:TheBlogTheme";

    private static readonly string[] _pageFeatures = ["OrchardCore.Templates", "OrchardCore.AdminTemplates", "OrchardCore.Templates.Assisted"];

    private readonly OrchardTestHost _host;

    public ThemeDesignerTemplatesTests(SiteResourcesTestHost fixture)
    {
        _host = fixture.Host;
    }

    [Fact]
    public async Task ThemeDesigner_BringsTheCoreTemplateFeaturesAlong_WithoutOrchardCoresTemplatePages()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            OrchardCoreFeatureIds.RecipesCore,
            OrchardCoreFeatureIds.Deployment,
            ThemeDesignerConstants.Features.ThemeDesigner);

        // Orchard Core's setup recipes turn its Templates feature on themselves.
        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "WithoutTemplatePages",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "feature", ["disable"] = new JsonArray("OrchardCore.Templates") }),
        });
        using var admin = await SignInAsync(tenant);

        // Act
        var features = await _host.InTenantAsync(tenant.Name, async services
            => (await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToArray());
        var dashboard = await GetAsync(admin, "Admin");
        var deploymentSteps = await _host.InTenantAsync(tenant.Name, services
            => Task.FromResult(services.GetServices<IDeploymentStepFactory>().Select(factory => factory.Name).ToArray()));

        // Assert
        Assert.Contains(OrchardCoreFeatureIds.TemplatesCore, features);
        Assert.Contains(OrchardCoreFeatureIds.AdminTemplatesCore, features);
        Assert.Contains(OrchardCoreFeatureIds.TemplatesAssistedCore, features);
        Assert.Empty(features.Intersect(_pageFeatures));
        Assert.Contains("/Admin/appearance-customizations", dashboard, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/Admin/Templates", dashboard, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AllTemplatesDeploymentStep", deploymentSteps);
        Assert.Contains("AllAdminTemplatesDeploymentStep", deploymentSteps);

        // Act: templates still arrive by recipe, and show in the list.
        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Templates",
            ["steps"] = new JsonArray(CreateStep("Templates", "Footer"), CreateStep("AdminTemplates", "Header")),
        });
        var list = await GetAsync(admin, "Admin/appearance-customizations");

        // Assert
        Assert.Contains(">Footer</a>", list, StringComparison.Ordinal);
        Assert.Contains(">Header</a>", list, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATemplateStartedFromTheActiveThemesFile_IsPublishedAndRemembersTheFile()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(OrchardTestHost.BlankRecipe, OrchardCoreFeatureIds.RecipesCore, "OrchardCore.Themes", ThemeDesignerConstants.Features.ThemeDesigner);
        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Theme",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "feature", ["enable"] = new JsonArray("TheBlogTheme") },
                new JsonObject { ["name"] = "themes", ["site"] = "TheBlogTheme", ["admin"] = "TheAdmin" }),
        });
        using var admin = await SignInAsync(tenant);

        // Act: the theme's Liquid files are listed, and one opens in the editor with its source.
        var files = await GetAsync(admin, $"Admin/appearance-customizations/files?kind=SiteTemplate&place={BlogTheme}&show=Liquid&search=Layout");
        var createPage = $"Admin/appearance-customizations/create?type=SiteTemplate&place={BlogTheme}&file=Layout";
        var page = await GetAsync(admin, createPage);
        var source = await _host.InTenantAsync(tenant.Name, async services =>
        {
            var templates = services.GetRequiredService<SourceTemplatesService>();
            var file = await SourceTemplatesService.FindTemplateAsync(templates.GetSource(ThemeTemplateSource.SourceName), "Layout", adminTemplates: false, "TheBlogTheme");

            return await templates.ReadAsync(file);
        });

        using var form = new FormUrlEncodedContent(
        [
            new("__RequestVerificationToken", OrchardTestHost.AntiforgeryToken(page)),
            new("Name", "Layout"),
            new("Content", source),
            new("submit", "Save"),
        ]);
        using var saved = await admin.PostAsync(createPage, form, TestContext.Current.CancellationToken);
        var (action, confirmation) = TestForm.Read(await GetAsync(admin, "Admin/appearance-customizations/publish"), "/appearance-customizations/publish");
        using var confirmed = new FormUrlEncodedContent(confirmation);
        using var published = await admin.PostAsync(action, confirmed, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("name=Layout", files, StringComparison.Ordinal);
        Assert.Contains("render_body", page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, published.StatusCode);

        var entry = await _host.InTenantAsync(tenant.Name, async services =>
        {
            var templates = services.GetRequiredService<SourceTemplatesService>();

            return await templates.GetEntryAsync(templates.GetSource(ThemeTemplateSource.SourceName), "Layout", adminTemplates: false, "TheBlogTheme");
        });
        Assert.True(entry.IsOverridden);
        Assert.True(entry.IsCloned);
        Assert.False(entry.IsModified);
        Assert.False(entry.IsSourceChanged);
    }

    private static JsonObject CreateStep(string name, string template)
        => new()
        {
            ["name"] = name,
            [name] = new JsonObject { [template] = new JsonObject { ["Content"] = "<div></div>" } },
        };

    private Task<HttpClient> SignInAsync(TestTenant tenant)
        => _host.CreateClientAsync(tenant.BaseAddress, TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

    private static async Task<string> GetAsync(HttpClient client, string address)
    {
        using var response = await client.GetAsync(address, TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode, $"{address} answered {(int)response.StatusCode}.");

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }
}
