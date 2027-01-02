using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.SqlServer;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.DataConnectors;

/// <summary>
/// The editor of a SQL Server connection that signs in as the site's host, on a tenant that may not (a connection made
/// before the host turned that off, or brought in by a recipe). Its sign-in is not in the list, so the editor showed the
/// first one instead, as if it were the one in use.
/// </summary>
public sealed class SqlServerConnectionJourneyTests
{
    private readonly SiteFixture _site;

    public SqlServerConnectionJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task AHostSignInThatIsNotAllowed_IsExplained_UntilAnotherIsSaved()
    {
        if (_site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The test sets up a tenant on the hosted site.");
        }

        // Arrange: not the default tenant, which may sign in as the host.
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, DataConnectorConstants.Features.SqlServer);

        foreach (var viewport in Viewport.All)
        {
            var id = await AddConnectionAsync(tenant, $"warehouse_{viewport.Name}", SqlServerAuthenticationType.Integrated);
            await using var page = await _site.OpenAsync(tenant.BaseAddress, viewport);
            await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

            var warning = page.Page.Locator(".alert-warning").Filter(new() { HasText = "signs in as the site's host" });

            // Act and assert
            await OpenAsync(page, id);
            await Assertions.Expect(warning).ToBeVisibleAsync();
            await CheckAsync(page, "sql-server-host-sign-in");

            await page.Page.GetByLabel("Login or client ID").FillAsync("reports");
            await page.Page.Locator("input[type='password']").First.FillAsync("Password1!");
            await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
            await page.Page.WaitForURLAsync(url => !url.Contains("/Edit/", StringComparison.OrdinalIgnoreCase));

            await OpenAsync(page, id);
            await Assertions.Expect(page.Page.GetByLabel("Login or client ID")).ToHaveValueAsync("reports");
            await Assertions.Expect(warning).ToHaveCountAsync(0);
            Assert.Empty(page.Problems);
        }
    }

    private static async Task OpenAsync(SitePage page, string id)
    {
        var response = await page.GotoAsync($"Admin/data-connectors/connections/Edit/{id}");
        Assert.True(response?.Ok, $"The editor answered {response?.Status}.");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private Task<string> AddConnectionAsync(TestTenant tenant, string name, SqlServerAuthenticationType authentication)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var connection = new DataConnection
            {
                ItemId = Guid.NewGuid().ToString("n")[..26],
                Name = name,
                DisplayText = "Warehouse",
                Connector = DataConnectorConstants.Connectors.SqlServer,
            };

            connection.Put(new SqlServerConnectionSettings { Server = "sql.example.com", Database = "Warehouse", Authentication = authentication });
            await services.GetRequiredService<IDataConnectionStore>().CreateAsync(connection);

            return connection.ItemId;
        });
}
