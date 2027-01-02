using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.AI.Chat.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.OpenAI.Core;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.AI;

/// <summary>
/// An administrator makes an office assistant from its starting point and asks it for overdue invoices. The profile, and
/// the model behind it, get the agents of the features that are on and no other; the answer comes from the site's own
/// invoices, through the invoicing agent. The model is a script: this shows that the parts work together, not how well a
/// real model does.
/// </summary>
public sealed class OfficeAssistantTemplateTests
{
    private const string ProfileName = "OfficeAssistant";
    private const string Question = "Which invoices are overdue?";
    private const string NoAgent = "I can't look up invoices for you here.";

    // The CRM, workforce, tickets, orders and other features are off, so their agents are not on the site.
    private static readonly string[] _features =
    [
        AIFeatureIds.Agent,
        AIConstants.Feature.Chat,
        AIConstants.Feature.ConnectionManagement,
        OpenAIConstants.Feature.Area,
        InvoicingConstants.Features.Area,
        InventoryConstants.Features.Inventory,
    ];

    private readonly SiteFixture _site;

    public OfficeAssistantTemplateTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_MakesAnOfficeAssistant_AndAsksItForOverdueInvoices(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        await using var model = await ScriptedModel.StartAsync(Answer);
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, _features);
        await _site.Host.RunRecipeAsync(tenant.Name, CreateModelRecipe(model));
        var invoiceNumber = await IssueOverdueInvoiceAsync(tenant.Name);
        var siteAgents = await GetSiteAgentsAsync(tenant.Name);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act: find the starting point in the picker.
        await page.GotoAsync("Admin/ai/profiles#new-profile");
        var picker = page.Page.Locator(".modal.show");
        await picker.GetByPlaceholder("Filter").FillAsync("office");
        var card = picker.Locator(".card").Filter(new() { Has = page.Page.GetByText("Office assistant", new() { Exact = true }) });
        await Assertions.Expect(card).ToBeVisibleAsync();
        await CheckAsync(page, "office-assistant-picker");
        await card.GetByRole(AriaRole.Link, new() { Name = "Start" }).ClickAsync();

        // Act: create the profile.
        await Assertions.Expect(page.Page.Locator("#Name")).ToHaveValueAsync(ProfileName);
        await CheckAsync(page, "office-assistant-setup");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Create profile" }).ClickAsync();
        await page.Page.WaitForURLAsync("**/ai/profile/edit/**");

        // Assert: the agents that are on are ticked, and the page says which ones were left out.
        await Assertions.Expect(page.Page.GetByText("These tools or agents of the starting point were left out").First).ToContainTextAsync("crm-agent");
        await page.Page.GetByRole(AriaRole.Tab, new() { Name = "Capabilities" }).ClickAsync();
        await Assertions.Expect(Agent(page, "Invoicing agent")).ToBeCheckedAsync();
        await Assertions.Expect(Agent(page, "Inventory agent")).ToBeCheckedAsync();
        await Assertions.Expect(Agent(page, "Content agent")).Not.ToBeCheckedAsync();
        await Assertions.Expect(Agent(page, "CRM agent")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.Locator("#tab-capabilities")).ToHaveCSSAsync("opacity", "1");
        await CheckAsync(page, "office-assistant-agents");

        var profile = await GetProfileAsync(tenant.Name);
        var agents = profile.GetOrCreate<AgentInvocationMetadata>().Names;
        Assert.Contains("invoicing-agent", agents);
        Assert.Empty(agents.Except(siteAgents));

        // Act: open a chat from the admin menu and ask.
        var menuItem = page.Page.Locator($"#adminMenu a[href*='/ai/chat/session/{profile.ItemId}']");
        await Assertions.Expect(menuItem).ToHaveCountAsync(1);
        await page.GotoAsync($"Admin/ai/chat/session/{profile.ItemId}", LoadState.Load);
        await Assertions.Expect(page.Page.GetByText(profile.WelcomeMessage)).ToBeVisibleAsync();
        await CheckAsync(page, "office-assistant-chat");

        await page.Page.GetByRole(AriaRole.Textbox, new() { Name = "Message AI chat" }).FillAsync(Question);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Send" }).ClickAsync();

        // Assert: the answer names the invoice, and the model was offered the profile's agents and none of their tools.
        await Assertions.Expect(page.Page.Locator(".ai-chat-messages").First).ToContainTextAsync($"{invoiceNumber}, Northwest Clinic: 1284 USD", new() { Timeout = 30_000 });
        await CheckAsync(page, "office-assistant-answer");

        // The first request with tools is the assistant's own; the title of the chat is asked for without any.
        var asked = model.Requests.First(request => ScriptedModel.GetToolNames(request).Length > 0);
        var offered = ScriptedModel.GetToolNames(asked);
        Assert.Empty(agents.Except(offered));
        Assert.DoesNotContain("crm-agent", offered);
        Assert.DoesNotContain("findInvoices", offered);

        // The instructions reach the model with the date filled in.
        Assert.Matches(@"Today is \w+, \d{4}-\d{2}-\d{2}\.", ScriptedModel.GetInstructions(asked));
    }

    [Fact]
    public async Task SomeoneWithoutAccessToInvoices_IsNotOfferedTheInvoicingAgent()
    {
        // Arrange: a clerk who may open the admin, chat with every profile and look at stock with the inventory agent, and nothing else.
        if (_site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        await using var model = await ScriptedModel.StartAsync(Answer);
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, _features);
        await _site.Host.RunRecipeAsync(tenant.Name, CreateModelRecipe(model));
        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Clerk",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "Roles",
                    ["Roles"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = "Clerk",
                        ["Permissions"] = new JsonArray("AccessAdminPanel", "QueryAnyAIProfile", "AccessAIAgent_inventory-agent", "ViewInventory"),
                    }),
                },
                new JsonObject
                {
                    ["name"] = "CreateAIProfileFromTemplate",
                    ["Profiles"] = new JsonArray(new JsonObject { ["TemplateId"] = "office-assistant", ["Name"] = ProfileName }),
                }),
        });
        await _site.Host.InTenantAsync(tenant.Name, services => OrchardTestHost.CreateUserAsync(services, "clerk", "Clerk"));
        var profile = await GetProfileAsync(tenant.Name);
        Assert.Contains("invoicing-agent", profile.GetOrCreate<AgentInvocationMetadata>().Names);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Desktop);
        await page.SignInAsync("clerk", TestSiteLogin.Password);

        // Act
        await page.GotoAsync($"Admin/ai/chat/session/{profile.ItemId}", LoadState.Load);
        await page.Page.GetByRole(AriaRole.Textbox, new() { Name = "Message AI chat" }).FillAsync(Question);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Send" }).ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.Locator(".ai-chat-messages").First).ToContainTextAsync(NoAgent, new() { Timeout = 30_000 });
        var offered = model.Requests.SelectMany(ScriptedModel.GetToolNames).Distinct().ToArray();
        Assert.Contains("inventory-agent", offered);
        Assert.DoesNotContain("invoicing-agent", offered);
        Assert.DoesNotContain("findInvoices", offered);
    }

    [Fact]
    public async Task ARecipe_MakesTheSameAssistant_WithTheAgentsThatAreOn()
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The test sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, _features);

        // Act: the last profile names an agent that the same step makes just before it.
        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "OfficeAssistant",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "AIProfileTemplate",
                    ["Templates"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = "desk",
                        ["DisplayText"] = "Desk",
                        ["Source"] = AITemplateSources.Profile,
                        ["Properties"] = new JsonObject
                        {
                            [nameof(ProfileTemplateMetadata)] = new JsonObject
                            {
                                ["ProfileType"] = nameof(AIProfileType.Chat),
                                ["AgentNames"] = new JsonArray("desk-helper", "crm-agent"),
                            },
                        },
                    }),
                },
                new JsonObject
                {
                    ["name"] = "CreateAIProfileFromTemplate",
                    ["Profiles"] = new JsonArray(
                        new JsonObject { ["TemplateId"] = "office-assistant", ["Name"] = ProfileName },
                        new JsonObject { ["TemplateId"] = "research-agent", ["Name"] = "desk-helper" },
                        new JsonObject { ["TemplateId"] = "desk", ["Name"] = "Desk" }),
                }),
        });

        // Assert
        var siteAgents = await GetSiteAgentsAsync(tenant.Name);
        var office = await GetProfileAsync(tenant.Name);
        var agents = office.GetOrCreate<AgentInvocationMetadata>().Names;
        Assert.Contains("invoicing-agent", agents);
        Assert.Empty(agents.Except(siteAgents));
        Assert.True(office.TryGetSettings<AIChatProfileSettings>(out var settings) && settings.IsOnAdminMenu);
        Assert.Equal(["desk-helper"], (await GetProfileAsync(tenant.Name, "Desk")).GetOrCreate<AgentInvocationMetadata>().Names);
    }

    // The assistant hands the question to the invoicing agent, which looks the invoices up and names what it found.
    private static ScriptedAnswer Answer(JsonObject request)
    {
        var offered = ScriptedModel.GetToolNames(request);
        var isAgent = offered.Contains("findInvoices");

        if (ScriptedModel.GetLastRole(request) == "tool")
        {
            var result = ScriptedModel.GetLastText(request);

            return new ScriptedAnswer(isAgent ? DescribeInvoices(result) : result);
        }

        if (isAgent)
        {
            return new ScriptedAnswer(null, "findInvoices", new JsonObject { ["status"] = "overdue" });
        }

        return offered.Contains("invoicing-agent")
            ? new ScriptedAnswer(null, "invoicing-agent", new JsonObject { ["prompt"] = "List the overdue invoices with their customers and amounts due." })
            : new ScriptedAnswer(offered.Length > 0 ? NoAgent : "Overdue Invoices");
    }

    private static string DescribeInvoices(string result)
    {
        var lines = JsonNode.Parse(result)["invoices"].AsArray()
            .Select(invoice => $"- {invoice["number"]}, {invoice["customer"]}: {invoice["amountDue"]} {invoice["currency"]}, due {invoice["dueDate"]}");

        return "These invoices are overdue:\n\n" + string.Join('\n', lines);
    }

    private static ILocator Agent(SitePage page, string name)
        => page.Page.Locator(".agent-item").GetByLabel(name, new() { Exact = true });

    private static JsonObject CreateModelRecipe(ScriptedModel model)
        => new()
        {
            ["name"] = "ScriptedModel",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "AIProviderConnections",
                    ["Connections"] = new JsonArray(new JsonObject
                    {
                        ["Source"] = OpenAIConstants.ClientName,
                        ["Name"] = "scripted",
                        ["DisplayText"] = "Scripted model",
                        ["Properties"] = new JsonObject
                        {
                            ["OpenAIConnectionMetadata"] = new JsonObject
                            {
                                ["Endpoint"] = model.Endpoint.ToString(),
                                ["ApiKey"] = "not-a-key",
                            },
                        },
                    }),
                },
                new JsonObject
                {
                    ["name"] = "AIDeployment",
                    ["Deployments"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = "scripted-chat",
                        ["ModelName"] = "scripted-chat",
                        ["ClientName"] = OpenAIConstants.ClientName,
                        ["ConnectionName"] = "scripted",
                        ["Properties"] = new JsonObject
                        {
                            ["AIDeploymentMetadata"] = new JsonObject
                            {
                                ["Features"] = new JsonArray("textGeneration", "toolCalling", "streaming"),
                            },
                        },
                    }),
                },
                new JsonObject
                {
                    ["name"] = "Settings",
                    ["DefaultAIDeploymentSettings"] = new JsonObject
                    {
                        ["DefaultChatDeploymentName"] = "scripted-chat",
                        ["DefaultUtilityDeploymentName"] = "scripted-chat",
                    },
                }),
        };

    private Task<string[]> GetSiteAgentsAsync(string tenantName)
        => _site.Host.InTenantAsync(tenantName, async services =>
        {
            var agents = await services.GetRequiredService<IAIProfileManager>().GetAsync(AIProfileType.Agent, TestContext.Current.CancellationToken);

            return agents.Select(agent => agent.Name).ToArray();
        });

    private Task<AIProfile> GetProfileAsync(string tenantName, string name = ProfileName)
        => _site.Host.InTenantAsync(tenantName, async services =>
            await services.GetRequiredService<IAIProfileManager>().FindByNameAsync(name, TestContext.Current.CancellationToken));

    private async Task<string> IssueOverdueInvoiceAsync(string tenantName)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var draftId = await _site.Host.InTenantAsync(tenantName, async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.NewAsync(cancellationToken: cancellationToken);

            invoice.Currency = "USD";
            invoice.DueDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30);
            invoice.BillTo = new DocumentParty { Contact = new ContactInfo { Name = "Northwest Clinic", Email = "billing@example.com" } };
            invoice.Lines.Add(new DocumentLine { Id = "line-1", Name = "Copier service, November", Quantity = 1m, UnitPrice = 1284m });

            await manager.CreateAsync(invoice, cancellationToken);

            return invoice.ItemId;
        });

        return await _site.Host.InTenantAsync(tenantName, async services =>
        {
            var issued = await services.GetRequiredService<IInvoiceCommandService>().IssueAsync(draftId, cancellationToken);
            Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

            return issued.Invoice.Number;
        });
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }
}
