using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Mcp;

/// <summary>
/// An assistant connected to the MCP server in its default session mode adds a customer, and a person finds the customer
/// under Customers and the call in the audit trail.
/// </summary>
public sealed class McpToolWritesJourneyTests
{
    private const string ApiKey = "mcp-journey-key-0123456789-abcdefghijkl";

    private readonly SiteFixture _site;

    public McpToolWritesJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACustomerAnAssistantAdds_IsInTheListAndTheAuditTrail(string viewportName)
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        // Act
        var answer = await CallToolInSessionAsync(tenant.BaseAddress, "saveCustomer", new JsonObject
        {
            ["firstName"] = "Nora",
            ["lastName"] = "Lindqvist",
            ["email"] = "nora.lindqvist@example.com",
        });

        // Assert
        Assert.Contains("The customer Nora Lindqvist was added.", answer, StringComparison.Ordinal);

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await page.GotoAsync("Admin/customers");
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Link, new() { Name = "Nora Lindqvist" })).ToBeVisibleAsync();
        await page.ScreenshotAsync("mcp-tool-writes-customers");
        Assert.Empty(page.Problems);

        await page.GotoAsync("Admin/AuditTrail");
        await Assertions.Expect(page.Page.GetByText("saveCustomer").First).ToBeVisibleAsync();
        await page.ScreenshotAsync("mcp-tool-writes-audit-trail");
        Assert.Empty(page.Problems);
    }

    private async Task<TestTenant> CreateTenantAsync()
    {
        if (_site.SkipReason is not null)
        {
            Assert.Skip(_site.SkipReason);
        }

        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            "OrchardCore.AuditTrail",
            "CrestApps.OrchardCore.Customers",
            "CrestApps.OrchardCore.AI.Agent",
            "CrestApps.OrchardCore.AI.Mcp.Server");

        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "McpJourney",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "Roles",
                    ["Roles"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = "Shop assistant",
                        ["Permissions"] = new JsonArray("ManageCustomers"),
                    }),
                },
                new JsonObject
                {
                    ["name"] = "settings",
                    ["McpServerSettings"] = new JsonObject
                    {
                        ["AuthenticationType"] = "ApiKey",
                        ["ApiKey"] = ApiKey,
                        ["KeyRoleName"] = "Shop assistant",
                        ["Tools"] = new JsonArray("saveCustomer"),
                    },
                }),
        });

        return tenant;
    }

    private static async Task<string> CallToolInSessionAsync(Uri siteAddress, string name, JsonObject arguments)
    {
        using var client = new HttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        client.DefaultRequestHeaders.Accept.ParseAdd("text/event-stream");

        var endpoint = new Uri(siteAddress, "mcp");

        using var initialized = await client.PostAsJsonAsync(endpoint, new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "initialize",
            ["params"] = new JsonObject
            {
                ["protocolVersion"] = "2025-06-18",
                ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject { ["name"] = "journey", ["version"] = "1" },
            },
        }, TestContext.Current.CancellationToken);

        initialized.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Add("Mcp-Session-Id", initialized.Headers.GetValues("Mcp-Session-Id").Single());

        using var called = await client.PostAsJsonAsync(endpoint, new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 2,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = name, ["arguments"] = arguments },
        }, TestContext.Current.CancellationToken);

        called.EnsureSuccessStatusCode();

        return await called.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }
}
