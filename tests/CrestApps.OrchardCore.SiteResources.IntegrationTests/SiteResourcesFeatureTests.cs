using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.SiteResources.IntegrationTests;

/// <summary>
/// The admin pages of Site Resources are optional: Site Resources Core alone keeps, serves, imports and exports the
/// resources, the Site Resources feature adds the pages, and the Theme Designer edits resources without them.
/// </summary>
public sealed partial class SiteResourcesFeatureTests : IClassFixture<SiteResourcesTestHost>
{
    private const string AdminPage = "Admin/site-resources";

    private readonly OrchardTestHost _host;

    public SiteResourcesFeatureTests(SiteResourcesTestHost fixture)
    {
        _host = fixture.Host;
    }

    [Fact]
    public async Task CoreAlone_ImportsServesAndExportsResources_WithoutAnAdminPage()
    {
        // Arrange
        var tenant = await _host.SetupTenantAsync(
            ShellSettings.DefaultShellName,
            OrchardTestHost.BlankRecipe,
            OrchardCoreFeatureIds.RecipesCore,
            OrchardCoreFeatureIds.Deployment);
        Assert.Contains(SiteResourcesConstants.Features.Core, await GetEnabledFeaturesAsync(tenant));

        // Act
        await _host.RunRecipeAsync(tenant.Name, CreateRecipe());

        // Assert: every visitor gets the stylesheet, on the page and from its own address.
        using var visitor = await _host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);
        var page = await GetAsync(visitor, "Login");
        var address = StylesheetRegex().Match(page);
        Assert.True(address.Success, "The page doesn't load the imported stylesheet.");
        Assert.Equal(".imported{margin:4px}", await GetAsync(visitor, WebUtility.HtmlDecode(address.Groups["href"].Value)));

        // Assert: it can be exported, and there is no page or menu item for it.
        Assert.Contains("SiteResourcesDeploymentStep", await _host.InTenantAsync(tenant.Name, services
            => Task.FromResult(services.GetServices<IDeploymentStepFactory>().Select(factory => factory.Name).ToArray())));
        using var admin = await SignInAsync(tenant);
        Assert.DoesNotContain("/" + AdminPage, await GetAsync(admin, "Admin"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.NotFound, await GetStatusAsync(admin, AdminPage));
        Assert.DoesNotContain(SiteResourcesConstants.Features.SiteResources, await GetEnabledFeaturesAsync(tenant));
    }

    [Fact]
    public async Task SiteResources_BringsTheCoreAlong_AndKeepsItsPagesAndMenu()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(OrchardTestHost.BlankRecipe, OrchardCoreFeatureIds.RecipesCore, SiteResourcesConstants.Features.SiteResources);
        await _host.RunRecipeAsync(tenant.Name, CreateRecipe());
        using var admin = await SignInAsync(tenant);

        // Act & Assert
        Assert.Contains(SiteResourcesConstants.Features.Core, await GetEnabledFeaturesAsync(tenant));
        Assert.Contains("/" + AdminPage, await GetAsync(admin, "Admin"), StringComparison.OrdinalIgnoreCase);

        var list = await GetAsync(admin, AdminPage);
        Assert.Contains("imported", list, StringComparison.Ordinal);

        var edit = EditLinkRegex().Match(list);
        Assert.True(edit.Success, "The list doesn't link to the resource's edit page.");
        Assert.Contains("SiteResource.Content", GetFieldNames(await GetAsync(admin, WebUtility.HtmlDecode(edit.Groups["href"].Value))));
    }

    [Fact]
    public async Task ThemeDesigner_WithoutTheSiteResourcesPages_OffersEveryFieldOfTheirEditor()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(OrchardTestHost.BlankRecipe, ThemeDesignerConstants.Features.ThemeDesigner);
        using var admin = await SignInAsync(tenant);
        Assert.DoesNotContain(SiteResourcesConstants.Features.SiteResources, await GetEnabledFeaturesAsync(tenant));
        Assert.Equal(HttpStatusCode.NotFound, await GetStatusAsync(admin, AdminPage));

        var profile = await ThemeProfilePages.AddProfileAsync(admin, "Standard");
        var createPage = profile + "/add/Script";
        var page = await GetAsync(admin, createPage);
        var fields = GetFieldNames(page);

        // Act: every value differs from its default.
        using var form = new FormUrlEncodedContent(
        [
            new("__RequestVerificationToken", OrchardTestHost.AntiforgeryToken(page)),
            new("SiteResource.Name", "slider"),
            new("SiteResource.Description", "Moves the slides."),
            new("SiteResource.Type", nameof(SiteResourceType.Script)),
            new("SiteResource.Content", "window.slider = true;"),
            new("SiteResource.Minify", "false"),
            new("SiteResource.Enabled", "false"),
            new("SiteResource.Target", nameof(SiteResourceTarget.Everywhere)),
            new("SiteResource.Themes", "TheAdmin"),
            new("SiteResource.Placement", nameof(SiteResourcePlacement.OnDemand)),
            new("SiteResource.Location", nameof(SiteResourceLocation.Head)),
            new("SiteResource.Dependencies", "jQuery, bootstrap"),
            new("SiteResource.Position", "7"),
            new("submit", "Save"),
        ]);
        using var saved = await admin.PostAsync(createPage, form, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);

        await ThemeProfilePages.PublishAsync(admin, profile);

        // Assert: the profile serves it, and the site's own resources stay as they were.
        Assert.Null(await _host.InTenantAsync(tenant.Name, async services
            => await services.GetRequiredService<INamedCatalogManager<SiteResource>>().FindByNameAsync("slider")));
        var resource = await _host.InTenantAsync(tenant.Name, async services
            => (await services.GetRequiredService<IThemeProfileContext>().GetActiveAsync())?.Content.FindResource("slider")?.Resource);
        Assert.NotNull(resource);
        Assert.Equal("Moves the slides.", resource.Description);
        Assert.Equal(SiteResourceType.Script, resource.Type);
        Assert.Equal("window.slider = true;", resource.Content);
        Assert.False(resource.Minify);
        Assert.False(resource.Enabled);
        Assert.Equal(SiteResourceTarget.Everywhere, resource.Target);
        Assert.Equal(["TheAdmin"], resource.Themes);
        Assert.Equal(SiteResourcePlacement.OnDemand, resource.Placement);
        Assert.Equal(SiteResourceLocation.Head, resource.Location);
        Assert.Equal(["jQuery", "bootstrap"], resource.Dependencies);
        Assert.Equal(7, resource.Position);

        // The two pages show one editor: turning the Site Resources pages on adds no field.
        await _host.EnableFeaturesAsync(tenant.Name, SiteResourcesConstants.Features.SiteResources);
        Assert.Equal(fields, GetFieldNames(await GetAsync(admin, AdminPage + "/create")));
    }

    private static JsonObject CreateRecipe()
        => new()
        {
            ["name"] = "SiteResources",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = SiteResourcesConstants.RecipeStepName,
                ["Resources"] = new JsonArray(new JsonObject
                {
                    ["Name"] = "imported",
                    ["Type"] = nameof(SiteResourceType.Stylesheet),
                    ["Content"] = ".imported { margin: 4px; }",
                    ["Target"] = nameof(SiteResourceTarget.Everywhere),
                    ["Placement"] = nameof(SiteResourcePlacement.Global),
                }),
            }),
        };

    private Task<HttpClient> SignInAsync(TestTenant tenant)
        => _host.CreateClientAsync(tenant.BaseAddress, TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

    private Task<string[]> GetEnabledFeaturesAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant.Name, async services
            => (await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToArray());

    private static async Task<string> GetAsync(HttpClient client, string address)
    {
        using var response = await client.GetAsync(address, TestContext.Current.CancellationToken);
        var content = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode, $"{address} answered {(int)response.StatusCode}.");

        return content;
    }

    private static async Task<HttpStatusCode> GetStatusAsync(HttpClient client, string address)
    {
        using var response = await client.GetAsync(address, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    private static string[] GetFieldNames(string page)
        => FieldRegex().Matches(page).Select(field => field.Groups["name"].Value).Distinct().Order(StringComparer.Ordinal).ToArray();

    [GeneratedRegex(@"<link[^>]*href=""(?<href>[^""]*/site-resources/imported\.css[^""]*)""")]
    private static partial Regex StylesheetRegex();

    [GeneratedRegex(@"href=""(?<href>[^""]*/Admin/site-resources/edit/[^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex EditLinkRegex();

    [GeneratedRegex(@"\sname=""(?<name>SiteResource\.\w+)""")]
    private static partial Regex FieldRegex();
}
