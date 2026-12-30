using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Agent.Forms;
using CrestApps.OrchardCore.AI.Agent.Settings;
using CrestApps.OrchardCore.Testing;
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

    private async Task<TestTenant> CreateSiteAsync(StandInModel model)
    {
        var tenant = await _host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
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
            "CrestApps.OrchardCore.OpenAI");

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
                        }
                      ],
                      "ContentParts": []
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
                                ["Names"] = new JsonArray(ListSiteSettingsGroupsTool.TheName, AddFormToContentItemTool.TheName),
                            },
                        },
                    }),
                }),
        });

        return tenant;
    }
}
