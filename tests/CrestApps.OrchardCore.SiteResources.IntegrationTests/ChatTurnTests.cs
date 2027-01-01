using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Agent.Agents;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Features;
using CrestApps.OrchardCore.AI.Agent.Forms;
using CrestApps.OrchardCore.AI.Agent.Settings;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.SiteResources.IntegrationTests;

/// <summary>
/// Runs whole chat turns: a person's message over the open connection of the chat, a model that calls a tool, and the tool on
/// the site. Turning a feature on starts the site anew, and the next message comes before any web request does.
/// </summary>
public sealed class ChatTurnTests : IClassFixture<SiteResourcesTestHost>
{
    private readonly OrchardTestHost _host;

    public ChatTurnTests(SiteResourcesTestHost fixture)
    {
        _host = fixture.Host;
    }

    [Fact]
    public async Task ATurnAfterFeaturesWereTurnedOn_HasTheSettingsPages_AndMakesAFormThatWorks()
    {
        // Arrange
        await using var model = await StandInModel.StartAsync();
        var tenant = await CreateSiteAsync(model);
        var cookies = await SiteBuildingTests.SignInAsync(tenant);
        var (profileId, pageId) = await _host.InTenantAsync(tenant.Name, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var page = await contentManager.NewAsync("LandingPage");
            page.DisplayText = "Contact us";
            await contentManager.CreateAsync(page, VersionOptions.Published);

            var profile = (await services.GetRequiredService<IAIProfileManager>().GetAsync(AIProfileType.Chat)).Single();

            return (profile.ItemId, page.ContentItemId);
        });

        await using var chat = await ChatConnection.OpenAsync(tenant, cookies);

        model.Call(ListSiteSettingsGroupsTool.TheName, []);
        await chat.SayAsync(profileId, "Which settings are there?");
        var before = model.GetResult(ListSiteSettingsGroupsTool.TheName);

        await _host.EnableFeaturesAsync(tenant.Name, "OrchardCore.Forms", "OrchardCore.Workflows.Http");

        // Act
        model.Call(ListSiteSettingsGroupsTool.TheName, []);
        await chat.SayAsync(profileId, "And now?");

        model.Call(AddFormToContentItemTool.TheName, new JsonObject
        {
            ["contentItemId"] = pageId,
            ["name"] = "Contact",
            ["fields"] = new JsonArray(new JsonObject { ["label"] = "Email", ["type"] = "email" }),
        });
        await chat.SayAsync(profileId, "Add a contact form");

        // Assert
        var after = model.GetResult(ListSiteSettingsGroupsTool.TheName);
        var form = model.GetResult(AddFormToContentItemTool.TheName);

        Assert.Contains("\"groupId\":\"general\"", before, StringComparison.Ordinal);
        Assert.Contains("\"saved\":true", form, StringComparison.Ordinal);
        Assert.Contains("\"groupId\":\"general\"", after, StringComparison.Ordinal);
    }

    // What went wrong in a real run: the person gave the address, the hours and prices in dollars, none of it reached the agent
    // that makes the design, and the site was called done.
    [Fact]
    public async Task WhatThePersonWrote_IsInTheDesign_WhenTheAgentWasNotToldIt()
    {
        // Arrange
        await using var model = await StandInModel.StartAsync();
        var tenant = await CreateSiteAsync(model, ThemeDesignerFeatures.ThemeDesigner, "OrchardCore.Themes", "OrchardCore.Autoroute", "OrchardCore.Lists", "OrchardCore.HomeRoute");
        var cookies = await SiteBuildingTests.SignInAsync(tenant);
        var profileId = await _host.InTenantAsync(tenant.Name, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();

            foreach (var (name, price) in new[] { ("Latte", 4.5m), ("Mocha", 5m) })
            {
                var drink = await contentManager.NewAsync("Drink");
                drink.DisplayText = name;
                ((JsonObject)drink.Content)["Drink"] = new JsonObject { ["Price"] = new JsonObject { ["Value"] = price } };
                await contentManager.CreateAsync(drink, VersionOptions.Published);
            }

            return (await services.GetRequiredService<IAIProfileManager>().GetAsync(AIProfileType.Chat)).Single().ItemId;
        });

        await using var chat = await ChatConnection.OpenAsync(tenant, cookies);

        // Act
        var refused = await DesignAsync(
            "Make a site for my coffee shop Bean There. We are at 214 Alder Street, Portland. We're open every day from 7am to 6pm. The menu: Latte $4.50, Mocha $5.00. We have a $900 budget.",
            new() { ["address"] = "", ["hours"] = "", ["phone"] = "", ["email"] = "", ["priceSign"] = "" });
        var applied = await DesignAsync("Go on", new() { ["address"] = "214 Alder Street, Portland", ["hours"] = "Every day, 7am to 6pm", ["phone"] = "", ["email"] = "" });
        var made = await ReadValuesAsync();

        // The person changes their mind about one thing, and the rest stays.
        await DesignAsync("Show the prices without a sign", new() { ["priceSign"] = "" });
        var withoutSign = await ReadValuesAsync();
        await DesignAsync("And a green accent", new() { ["accent"] = "#14532d" });
        var green = await ReadValuesAsync();

        // Assert
        Assert.StartsWith("Nothing was changed", refused, StringComparison.Ordinal);
        Assert.Contains("214 Alder Street", refused, StringComparison.Ordinal);
        Assert.Contains("7am to 6pm", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("phone (", refused, StringComparison.Ordinal);
        Assert.Contains("has the design 'Hearth'", applied, StringComparison.Ordinal);
        Assert.Equal("$", made["priceSign"]);
        Assert.Equal(string.Empty, withoutSign["priceSign"]);
        Assert.Equal(string.Empty, green["priceSign"]);
        Assert.Equal("#14532d", green["accent"]);
        Assert.Equal("214 Alder Street, Portland", green["address"]);
        Assert.Equal("Every day, 7am to 6pm", green["hours"]);

        async Task<string> DesignAsync(string message, JsonObject values)
        {
            var arguments = new JsonObject { ["design"] = "hearth", ["values"] = values };

            if (values.ContainsKey("phone"))
            {
                arguments["newProfile"] = "Beans";
            }

            model.Call(ThemeDesignerAgentStartup.AgentName, new JsonObject { ["prompt"] = "Design the site of Bean There." });
            model.ThenCall(ApplyStarterDesignTool.TheName, arguments);
            await chat.SayAsync(profileId, message);

            var result = model.GetResult(ApplyStarterDesignTool.TheName);
            TestContext.Current.TestOutputHelper?.WriteLine(result);

            return result;
        }

        Task<Dictionary<string, string>> ReadValuesAsync()
            => SiteBuildingTests.InRequestAsync(_host, tenant, cookies, async services =>
            {
                var profiles = services.GetRequiredService<IThemeProfileManager>();

                return (await profiles.GetAsync((await profiles.ListAsync()).Single(profile => profile.Name == "Beans").ProfileId)).StarterDesign.Settings.Values.ToDictionary(value => value.Key, value => value.Value);
            });
    }

    // What went wrong in a real run with a profile someone made by ticking the agents: the menu and the events were plain pages
    // with a title, the drinks were drafts that no page showed, and the person was told that all of it was there.
    [Fact]
    public async Task AProfileWithOnlyTheAgents_LeadsThem_AndIsToldWhatVisitorsCannotSee()
    {
        // Arrange
        await using var model = await StandInModel.StartAsync();
        var tenant = await CreateSiteAsync(
            model,
            [ContentTypeAgentStartup.AgentName, ContentAgentStartup.AgentName, ThemeDesignerAgentStartup.AgentName],
            [],
            ThemeDesignerFeatures.ThemeDesigner, "OrchardCore.Themes", "OrchardCore.Autoroute", "OrchardCore.Lists", "OrchardCore.HomeRoute");
        var cookies = await SiteBuildingTests.SignInAsync(tenant);
        var profileId = await _host.InTenantAsync(tenant.Name, async services =>
        {
            // The sample the site came with.
            var contentManager = services.GetRequiredService<IContentManager>();
            var sample = await contentManager.NewAsync("LandingPage");
            sample.DisplayText = "Man must explore";
            await contentManager.CreateAsync(sample, VersionOptions.Published);

            return (await services.GetRequiredService<IAIProfileManager>().GetAsync(AIProfileType.Chat)).Single().ItemId;
        });

        await using var chat = await ChatConnection.OpenAsync(tenant, cookies);

        // Act
        var draft = await SaveAsync("A site for my coffee shop with a Latte. Contact form messages go to admin@example.com.", new JsonObject { ["ContentType"] = "Drink", ["TitlePart"] = new JsonObject { ["Title"] = "Latte" } }, isDraft: true);
        var page = await SaveAsync("And a menu page", new JsonObject { ["ContentType"] = "WebPage", ["TitlePart"] = new JsonObject { ["Title"] = "Menu" } }, isDraft: false);

        await SaveAsync("And a contact page", new JsonObject { ["ContentType"] = "WebPage", ["TitlePart"] = new JsonObject { ["Title"] = "Write to admin@example.com" } }, isDraft: false);

        model.Call(CheckSitePagesTool.TheName, []);
        await chat.SayAsync(profileId, "Is it done?");
        var check = model.GetResult(CheckSitePagesTool.TheName);

        var withEmail = await DesignAsync("admin@example.com");
        var design = await DesignAsync("");
        var designAnswer = model.GetResult(ThemeDesignerAgentStartup.AgentName);

        foreach (var result in new[] { draft.Tool, draft.Agent, page.Tool, page.Agent, check, withEmail, design, designAnswer })
        {
            TestContext.Current.TestOutputHelper?.WriteLine(result + "\n-----");
        }

        // Assert: the profile has neither a system message nor a tool of its own.
        var first = model.Requests[0];
        Assert.Contains("# Building a site", first.Instructions, StringComparison.Ordinal);
        Assert.Contains(CheckSitePagesTool.TheName, first.Tools);
        Assert.DoesNotContain("# Building a site", model.Requests.First(request => request.Tools.Contains(CreateOrUpdateContentTool.TheName)).Instructions, StringComparison.Ordinal);

        Assert.Contains("is in no list", draft.Tool, StringComparison.Ordinal);
        Assert.Contains("No page shows the Drink item 'Latte'", draft.Agent, StringComparison.Ordinal);
        Assert.Contains("only a draft", draft.Agent, StringComparison.Ordinal);
        Assert.DoesNotContain("Man must explore", draft.Agent, StringComparison.Ordinal);

        Assert.Contains("only the title", page.Tool, StringComparison.Ordinal);
        Assert.Contains("The page 'Menu'", page.Agent, StringComparison.Ordinal);

        Assert.Contains("No page shows the Drink item", check, StringComparison.Ordinal);
        Assert.Contains("The page shows only its title", check, StringComparison.Ordinal);

        // The person wrote where the messages go, and not that visitors should read the address.
        Assert.Contains("Visitors read admin@example.com", check, StringComparison.Ordinal);
        Assert.Contains("Nothing was changed. email has admin@example.com", withEmail, StringComparison.Ordinal);

        Assert.Contains("shows LandingPage, and none of that was made since this chat began", design, StringComparison.Ordinal);
        Assert.Contains("It doesn't show Drink", designAnswer, StringComparison.Ordinal);

        async Task<string> DesignAsync(string email)
        {
            model.Call(ThemeDesignerAgentStartup.AgentName, new JsonObject { ["prompt"] = "Design the site." });
            model.ThenCall(ApplyStarterDesignTool.TheName, new JsonObject
            {
                ["design"] = "hearth",
                ["newProfile"] = "Beans",
                ["values"] = new JsonObject { ["address"] = "", ["hours"] = "", ["phone"] = "", ["email"] = email },
                ["sections"] = new JsonArray(new JsonObject { ["contentType"] = "LandingPage" }),
            });
            await chat.SayAsync(profileId, "Now the design");

            return model.GetResult(ApplyStarterDesignTool.TheName);
        }

        async Task<(string Tool, string Agent)> SaveAsync(string message, JsonObject contentItem, bool isDraft)
        {
            model.Call(ContentAgentStartup.AgentName, new JsonObject { ["prompt"] = message });
            model.ThenCall(CreateOrUpdateContentTool.TheName, new JsonObject { ["contentItem"] = contentItem.ToJsonString(), ["isDraft"] = isDraft });
            await chat.SayAsync(profileId, message);

            return (model.GetResult(CreateOrUpdateContentTool.TheName), model.GetResult(ContentAgentStartup.AgentName));
        }
    }

    // A site needs its types after its features and before its forms. The chat asks the person about each of them, and goes on
    // after every question with the features that are on by then, so nobody has to write "continue".
    [Fact]
    public async Task FeaturesTurnedOnInAnAnswer_GiveTheAgentsTheirTools_AfterTheNextQuestionOfTheSameAnswer()
    {
        // Arrange
        await using var model = await StandInModel.StartAsync();
        var tenant = await CreateSiteAsync(model, [SiteConfigurationAgentStartup.AgentName, ContentTypeAgentStartup.AgentName, ContentAgentStartup.AgentName], []);
        var cookies = await SiteBuildingTests.SignInAsync(tenant);
        var (profileId, pageId) = await _host.InTenantAsync(tenant.Name, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var page = await contentManager.NewAsync("LandingPage");
            page.DisplayText = "Contact us";
            await contentManager.CreateAsync(page, VersionOptions.Published);

            return ((await services.GetRequiredService<IAIProfileManager>().GetAsync(AIProfileType.Chat)).Single().ItemId, page.ContentItemId);
        });

        await using var chat = await ChatConnection.OpenAsync(tenant, cookies);

        // Act
        model.Call(SiteConfigurationAgentStartup.AgentName, new JsonObject { ["prompt"] = "Turn on forms." });
        model.ThenCall(EnableFeatureTool.TheName, new JsonObject { ["featureIds"] = new JsonArray("OrchardCore.Forms", "OrchardCore.Workflows.Http") });
        model.ThenCall(ContentTypeAgentStartup.AgentName, new JsonObject { ["prompt"] = "Make a type for events." });
        model.ThenCall(SaveContentTypeTool.TheName, new JsonObject { ["name"] = "Event", ["displayName"] = "Event", ["parts"] = new JsonArray("TitlePart") });
        model.ThenCall(ContentAgentStartup.AgentName, new JsonObject { ["prompt"] = "Add a contact form." });
        model.ThenCall(AddFormToContentItemTool.TheName, new JsonObject
        {
            ["contentItemId"] = pageId,
            ["name"] = "Contact",
            ["fields"] = new JsonArray(new JsonObject { ["label"] = "Email", ["type"] = "email" }),
        });
        await chat.SayAsync(profileId, "I want a contact form");

        // Assert
        Assert.Contains("enabled successfully", model.GetResult(EnableFeatureTool.TheName), StringComparison.Ordinal);
        Assert.Contains("\"saved\":true", model.GetResult(AddFormToContentItemTool.TheName), StringComparison.Ordinal);
    }

    private Task<TestTenant> CreateSiteAsync(StandInModel model, params string[] otherFeatures)
        => CreateSiteAsync(model, [ThemeDesignerAgentStartup.AgentName], [ListSiteSettingsGroupsTool.TheName, AddFormToContentItemTool.TheName], otherFeatures);

    private async Task<TestTenant> CreateSiteAsync(StandInModel model, string[] agents, string[] tools, params string[] otherFeatures)
    {
        var tenant = await _host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            [.. otherFeatures,
            OrchardCoreFeatureIds.RecipesCore,
            "OrchardCore.Contents",
            "OrchardCore.ContentTypes",
            "OrchardCore.ContentFields",
            "OrchardCore.Title",
            "OrchardCore.Flows",
            "OrchardCore.Widgets",
            "CrestApps.OrchardCore.AI.Agent",
            "CrestApps.OrchardCore.AI.Chat",
            "CrestApps.OrchardCore.AI.ConnectionManagement",
            "CrestApps.OrchardCore.OpenAI"]);

        await _host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Chat",
            ["steps"] = new JsonArray(
                JsonNode.Parse("""
                    {
                      "name": "ContentDefinition",
                      "ContentTypes": [
                        {
                          "Name": "LandingPage", "DisplayName": "Landing page", "Settings": { "ContentTypeSettings": { "Listable": true, "Creatable": true, "Draftable": true, "Versionable": true } },
                          "ContentTypePartDefinitionRecords": [
                            { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                            { "PartName": "FlowPart", "Name": "FlowPart", "Settings": {} }
                          ]
                        },
                        {
                          "Name": "WebPage", "DisplayName": "Web page", "Settings": { "ContentTypeSettings": { "Listable": true, "Creatable": true, "Draftable": true, "Versionable": true } },
                          "ContentTypePartDefinitionRecords": [
                            { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                            { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": { "AutoroutePartSettings": { "Pattern": "{{ ContentItem.DisplayText | slugify }}" } } },
                            { "PartName": "FlowPart", "Name": "FlowPart", "Settings": {} }
                          ]
                        },
                        {
                          "Name": "Drink", "DisplayName": "Drink", "Settings": { "ContentTypeSettings": { "Listable": true, "Creatable": true, "Draftable": true, "Versionable": true } },
                          "ContentTypePartDefinitionRecords": [
                            { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                            { "PartName": "Drink", "Name": "Drink", "Settings": {} }
                          ]
                        }
                      ],
                      "ContentParts": [
                        {
                          "Name": "Drink", "Settings": {},
                          "ContentPartFieldDefinitionRecords": [
                            { "FieldName": "NumericField", "Name": "Price", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Price" }, "NumericFieldSettings": { "Scale": 2 } } }
                          ]
                        }
                      ]
                    }
                    """),
                new JsonObject
                {
                    ["name"] = "AIProviderConnections",
                    ["Connections"] = new JsonArray(new JsonObject
                    {
                        ["Source"] = "OpenAI",
                        ["Name"] = "stand-in",
                        ["DisplayText"] = "Stand-in",
                        ["Properties"] = new JsonObject
                        {
                            ["OpenAIConnectionMetadata"] = new JsonObject { ["Endpoint"] = model.Endpoint.ToString(), ["ApiKey"] = "not-a-key" },
                        },
                    }),
                },
                new JsonObject
                {
                    ["name"] = "AIDeployment",
                    ["Deployments"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = "stand-in",
                        ["ClientName"] = "OpenAI",
                        ["ConnectionName"] = "stand-in",
                        ["Properties"] = new JsonObject
                        {
                            ["AIDeploymentMetadata"] = new JsonObject
                            {
                                ["Features"] = new JsonArray(AIDeploymentFeatureNames.TextGeneration, AIDeploymentFeatureNames.Streaming, AIDeploymentFeatureNames.ToolCalling),
                            },
                        },
                    }),
                },
                new JsonObject
                {
                    ["name"] = "AIProfile",
                    ["Profiles"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = "builder",
                        ["DisplayText"] = "Builder",
                        ["Type"] = "Chat",
                        ["ChatDeploymentName"] = "stand-in",
                        ["PastMessagesCount"] = 10,
                        ["Properties"] = new JsonObject
                        {
                            ["FunctionInvocationMetadata"] = new JsonObject
                            {
                                ["Names"] = new JsonArray([.. tools.Select(name => (JsonNode)name)]),
                            },
                            ["AgentInvocationMetadata"] = new JsonObject { ["Names"] = new JsonArray([.. agents.Select(name => (JsonNode)name)]) },
                        },
                    }),
                }),
        });

        return tenant;
    }
}
