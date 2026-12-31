using System.Text.Json.Nodes;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.AI;

/// <summary>
/// A manager opens the AI usage report to see what the AI agents cost and which cost the most. The usage comes from real
/// chats of the site with a made-up model (<see cref="JourneyAIModel"/>), so the journey also proves that an agent's own
/// requests are counted as the agent's, and not as those of the chat that called it.
/// </summary>
public sealed class AIAgentCostsJourneyTests
{
    private const string LargeModel = "journey-large";
    private const string SmallModel = "journey-small";
    private const string LocalModel = "journey-local";

    private static bool _seeded;

    private readonly SiteFixture _site;

    public AIAgentCostsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheUsageReport_ShowsWhatEachAgentCost_TheMostExpensiveFirst(string viewportName)
    {
        // Arrange
        await UseAIAsync();
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        await page.GotoAsync("Admin/Reports/view/ai-usage-analytics");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Show", Exact = true }).ClickAsync();

        // Assert: each request is 12,000 tokens in and 1,500 out, which is $0.0585 on the large model and $0.0049 on the
        // small one. The research agent ran once in each of the three support chats, and each of those chats made two
        // requests of its own: one to ask the agent and one to answer.
        var table = Section(page, "Cost by AI agent").Locator("table");
        await Assertions.Expect(table).ToBeVisibleAsync();
        Assert.Equal(
        [
            "Research agent|Agent|USD 0.1755|50.7%|3|3|40500",
            "Sales assistant|Chat|USD 0.1170|33.8%|2|2|27000",
            "Customer support|Chat|USD 0.0293|8.5%|6|3|81000",
            "Ticket triage|Utility|USD 0.0195|5.6%|4|-|54000",
            "Site helper|Chat|-|-|1|1|13500",
            "No AI agent|-|USD 0.0049|1.4%|1|-|13500",
        ], await RowsAsync(table));

        var bars = Section(page, "Most expensive AI agents");
        await Assertions.Expect(bars).ToContainTextAsync("Research agent");
        await Assertions.Expect(bars).Not.ToContainTextAsync("Site helper");
        Assert.Equal(4, await bars.GetByRole(AriaRole.Progressbar).CountAsync());

        await page.ScreenshotAsync("ai-agent-costs");
        PageAssert.NoFindings("AI usage analytics", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }

    private static ILocator Section(SitePage page, string title)
        => page.Page.Locator("section.report-section").Filter(new() { Has = page.Page.GetByRole(AriaRole.Heading, new() { Name = title, Exact = true }) });

    private static async Task<string[]> RowsAsync(ILocator table)
    {
        var rows = new List<string>();

        foreach (var row in await table.Locator("tbody tr").AllAsync())
        {
            rows.Add(string.Join('|', (await row.Locator("td").AllInnerTextsAsync()).Select(cell => cell.Trim())));
        }

        return [.. rows];
    }

    private async Task UseAIAsync()
    {
        if (_site.SkipReason is not null)
        {
            Assert.Skip(_site.SkipReason);
        }

        if (_site.Host is null)
        {
            Assert.Skip("The test uses its own AI provider on the hosted site.");
        }

        if (_seeded)
        {
            return;
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, AIConstants.Feature.UsageAnalytics);
        await _site.Host.RunRecipeAsync(ShellSettings.DefaultShellName, new JsonObject
        {
            ["name"] = "JourneyAI",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "AIDeployment",
                    ["Deployments"] = new JsonArray(
                        Deployment(LargeModel, inputPrice: 3m, outputPrice: 15m),
                        Deployment(SmallModel, inputPrice: 0.25m, outputPrice: 1.25m),
                        Deployment(LocalModel)),
                },
                new JsonObject
                {
                    ["name"] = "AIProfile",
                    ["Profiles"] = new JsonArray(
                        Profile("research-agent", "Research agent", AIProfileType.Agent, LargeModel, new JsonObject
                        {
                            ["AIAgentAccessMetadata"] = new JsonObject { ["Callers"] = "Anyone" },
                            ["AgentMetadata"] = new JsonObject { ["Availability"] = "OnDemand", ["AllowToolInvocation"] = true },
                        }),
                        Profile("customer-support", "Customer support", AIProfileType.Chat, SmallModel, new JsonObject
                        {
                            ["AgentInvocationMetadata"] = new JsonObject { ["Names"] = new JsonArray("research-agent") },
                        }),
                        Profile("sales-assistant", "Sales assistant", AIProfileType.Chat, LargeModel),
                        Profile("site-helper", "Site helper", AIProfileType.Chat, LocalModel),
                        Profile("ticket-triage", "Ticket triage", AIProfileType.Utility, SmallModel)),
                }),
        });

        await ChatAsync("customer-support", times: 3);
        await ChatAsync("sales-assistant", times: 2);
        await ChatAsync("site-helper", times: 1);
        await RunWithoutAChatAsync("ticket-triage", times: 4);

        // Not an agent's: a request a feature sends on its own, such as indexing.
        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var client = await services.GetRequiredService<IAIClientFactory>().CreateChatClientAsync(await DeploymentAsync(services, SmallModel));
            await client.GetResponseAsync("Describe this document.");
        });

        _seeded = true;
    }

    // Answers a message as the chat hub and the completion API do: in a chat session, through the profile's orchestrator.
    private async Task ChatAsync(string profileName, int times)
    {
        for (var i = 0; i < times; i++)
        {
            // Each conversation asks something else: the same question is answered from the cache, which costs nothing.
            var message = $"Can you help me with order {i + 1}?";

            await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            {
                var profile = await services.GetRequiredService<IAIProfileManager>().FindByNameAsync(profileName);
                var session = await services.GetRequiredService<IAIChatSessionManager>().NewAsync(profile, new NewAIChatSessionContext());

                using var invocation = AIInvocationScope.Begin();
                var context = await services.GetRequiredService<IOrchestrationContextBuilder>().BuildAsync(profile, orchestration =>
                {
                    orchestration.UserMessage = message;
                    orchestration.CompletionContext.AdditionalProperties[AICompletionContextKeys.Session] = session;
                });

                invocation.Context.CompletionContext = context.CompletionContext;
                invocation.Context.ChatSession = session;

                await foreach (var _ in services.GetRequiredService<IOrchestratorResolver>().Resolve(profile.OrchestratorName).ExecuteStreamingAsync(context))
                {
                }
            });
        }
    }

    // Runs a profile as a workflow, a ticket or the utility API does, with no chat session.
    private async Task RunWithoutAChatAsync(string profileName, int times)
    {
        for (var i = 0; i < times; i++)
        {
            var message = $"Which desk is ticket {i + 1} for?";

            await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            {
                var profile = await services.GetRequiredService<IAIProfileManager>().FindByNameAsync(profileName);
                var context = await services.GetRequiredService<IAICompletionContextBuilder>().BuildAsync(profile);

                using var agentScope = AIAgentUsageScope.Begin(profile);
                await services.GetRequiredService<IAICompletionService>().CompleteAsync(await DeploymentAsync(services, SmallModel), [new ChatMessage(ChatRole.User, message)], context);
            });
        }
    }

    private static async Task<AIDeployment> DeploymentAsync(IServiceProvider services, string name)
        => await services.GetRequiredService<IAIDeploymentManager>().FindByNameAsync(name);

    private static JsonObject Deployment(string name, decimal? inputPrice = null, decimal outputPrice = 0)
    {
        var deployment = new JsonObject
        {
            ["Name"] = name,
            ["ModelName"] = name,
            ["ClientName"] = JourneyAIModel.ClientName,
            ["Properties"] = new JsonObject
            {
                ["AIDeploymentMetadata"] = new JsonObject
                {
                    ["Features"] = new JsonArray(AIDeploymentFeatureNames.TextGeneration, AIDeploymentFeatureNames.ToolCalling, AIDeploymentFeatureNames.Streaming),
                },
            },
        };

        if (inputPrice is not null)
        {
            deployment["Pricing"] = new JsonObject
            {
                ["Currency"] = "USD",
                ["Prices"] = new JsonArray(
                    new JsonObject { ["Meter"] = AIUsageMeters.InputTokens, ["Amount"] = inputPrice, ["Per"] = 1_000_000 },
                    new JsonObject { ["Meter"] = AIUsageMeters.OutputTokens, ["Amount"] = outputPrice, ["Per"] = 1_000_000 }),
            };
        }

        return deployment;
    }

    private static JsonObject Profile(string name, string displayText, AIProfileType type, string deployment, JsonObject properties = null)
        => new()
        {
            ["Name"] = name,
            ["DisplayText"] = displayText,
            ["Description"] = displayText,
            ["Type"] = type.ToString(),
            ["ChatDeploymentName"] = deployment,
            ["Properties"] = properties ?? [],
        };
}
