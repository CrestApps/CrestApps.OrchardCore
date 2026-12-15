using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Settings;
using CrestApps.OrchardCore.AI.Agent.Widgets;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Deployment;
using OrchardCore.Deployment.Services;
using OrchardCore.Json;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// saveCustomSettings and saveLayerWidget change the one item they were asked to change: the parts they are given can't
/// name another content item, and the finished item is checked again before anything is saved.
/// </summary>
public sealed class SaveContentPartsToolsTests
{
    private const string OtherNestedItem = """{"FlowPart":{"Widgets":[{"ContentType":"Template","ContentItemId":"other-page"}]}}""";

    private const string NestedTemplate = """{"FlowPart":{"Widgets":[{"ContentType":"Template","TemplatePart":{"Text":"{{ 1 }}"}}]}}""";

    [Theory]
    [InlineData(OtherNestedItem, "'other-page' is not the ID of an item nested in 'Banner'")]
    [InlineData("""{"ContentItemId":"other-page"}""", "'ContentItemId' is not a part of 'Banner'")]
    public async Task SaveCustomSettings_ThatNamesAnotherContentItem_LoadsAndSavesNothing(string settings, string reason)
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await SaveSettingsAsync(harness, settings);

        // Assert
        Assert.StartsWith($"Nothing was saved: {reason}", result, StringComparison.Ordinal);
        harness.ContentManager.Verify(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()), Times.Never);
        harness.SiteService.Verify(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>()), Times.Never);
    }

    [Fact]
    public async Task SaveCustomSettings_TakesTheNestedItemsItHas_AndNewOnes()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = AgentToolTestContext.ReadJson(await SaveSettingsAsync(
            harness,
            """{"FlowPart":{"Widgets":[{"ContentType":"Template","ContentItemId":"nested-1","TemplatePart":{"Text":"Changed"}},{"ContentType":"Template"}]}}"""));

        // Assert
        Assert.True(result.GetProperty("saved").GetBoolean());
        var widgets = harness.Site.Properties["Banner"]["FlowPart"]["Widgets"].AsArray();
        Assert.Equal(2, widgets.Count);
        Assert.Equal("Changed", widgets[0]["TemplatePart"]["Text"].GetValue<string>());
    }

    [Fact]
    public async Task SaveCustomSettings_WhenANestedItemNeedsMorePermission_SavesNothing()
    {
        // Arrange
        var harness = new Harness();
        harness.Authorization.Fail = (_, resource) => HoldsTemplate(resource);

        // Act
        var result = await SaveSettingsAsync(harness, NestedTemplate);

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        harness.SiteService.Verify(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>()), Times.Never);
    }

    [Theory]
    [InlineData(OtherNestedItem, "'other-page' is not the ID of an item nested in 'Container'")]
    [InlineData("""{"ContentItemId":"other-page"}""", "'ContentItemId' is not a part of 'Container'")]
    [InlineData("""{"Owner":"user-1"}""", "'Owner' is not a part of 'Container'")]
    public async Task SaveLayerWidget_ThatNamesAnotherContentItem_LoadsAndSavesNothing(string parts, string reason)
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await SaveWidgetAsync(harness, parts, "widget-1");

        // Assert
        Assert.StartsWith($"Nothing was saved: {reason}", result, StringComparison.Ordinal);
        harness.ContentManager.Verify(manager => manager.GetAsync("other-page", It.IsAny<VersionOptions>()), Times.Never);
        harness.VerifyNoWidgetSaved();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("widget-1")]
    public async Task SaveLayerWidget_WhenTheNewPartsNeedMorePermission_SavesNothing_AndLeavesNoDraft(string contentItemId)
    {
        // Arrange
        var harness = new Harness((_, resource) => !HoldsTemplate(resource));

        // Act
        var result = await SaveWidgetAsync(harness, NestedTemplate, contentItemId);

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        harness.VerifyNoWidgetSaved();
    }

    [Fact]
    public async Task SaveLayerWidget_WhenTheWidgetIsNotValid_LeavesNoDraft()
    {
        // Arrange
        var harness = new Harness();
        harness.Validation.Fail(new System.ComponentModel.DataAnnotations.ValidationResult("The title is required."));

        // Act
        var result = await SaveWidgetAsync(harness, NestedTemplate, "widget-1");

        // Assert
        Assert.Equal("Nothing was saved: The title is required.", result);
        harness.VerifyNoWidgetSaved();
    }

    [Fact]
    public async Task SaveLayerWidget_ForAWidgetTheCallerMayChange_PublishesTheNewParts()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = AgentToolTestContext.ReadJson(await SaveWidgetAsync(harness, NestedTemplate, "widget-1"));

        // Assert
        Assert.True(result.GetProperty("saved").GetBoolean());
        Assert.Equal("Always", result.GetProperty("widget").GetProperty("layer").GetString());
        var nested = JObject.FromObject(harness.Widget)["FlowPart"]["Widgets"].AsArray();
        Assert.Equal("{{ 1 }}", Assert.Single(nested)["TemplatePart"]["Text"].GetValue<string>());
        harness.ContentManager.Verify(manager => manager.PublishAsync(harness.Widget), Times.Once);
    }

    private static bool HoldsTemplate(object resource)
        => resource is ContentItem item && JObject.FromObject(item).ToJsonString().Contains("TemplatePart", StringComparison.Ordinal);

    private static Task<string> SaveSettingsAsync(Harness harness, string settings)
        => AgentToolTestContext.InvokeAsync(new SaveCustomSettingsTool(), harness.Services, new()
        {
            ["settingsType"] = "Banner",
            ["settings"] = JsonNode.Parse(settings),
        });

    private static Task<string> SaveWidgetAsync(Harness harness, string parts, string contentItemId)
        => AgentToolTestContext.InvokeAsync(new SaveLayerWidgetTool(), harness.Services, new()
        {
            ["contentItemId"] = contentItemId,
            ["contentType"] = "Container",
            ["layer"] = "Always",
            ["zone"] = "Content",
            ["parts"] = JsonNode.Parse(parts),
        });

    /// <summary>
    /// A settings group and a widget on the Always layer, both with a Flow part that takes other widgets.
    /// </summary>
    private sealed class Harness
    {
        private static readonly JsonSerializerOptions _serializerOptions = new DocumentJsonSerializerOptions().SerializerOptions;

        public Harness(Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize = null)
        {
            ContentTypeDefinition[] definitions =
            [
                new ContentTypeDefinitionBuilder().WithName("Banner").Stereotype("CustomSettings").WithPart("FlowPart").Build(),
                new ContentTypeDefinitionBuilder().WithName("Container").Stereotype("Widget").WithPart("FlowPart").Build(),
                new ContentTypeDefinitionBuilder().WithName("Template").Stereotype("Widget").WithPart("TemplatePart").Build(),
            ];

            var contentDefinitionManager = new Mock<IContentDefinitionManager>();
            contentDefinitionManager.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync(definitions);
            contentDefinitionManager
                .Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>()))
                .ReturnsAsync((string name) => definitions.FirstOrDefault(definition => definition.Name == name));

            Widget = JsonSerializer.Deserialize<ContentItem>(
                """
                {
                  "ContentItemId": "widget-1",
                  "ContentType": "Container",
                  "Latest": true,
                  "Published": true,
                  "LayerMetadata": { "Layer": "Always", "Zone": "Content", "Position": 1 },
                  "FlowPart": { "Widgets": [] }
                }
                """,
                _serializerOptions);

            ContentManager.Setup(manager => manager.GetAsync("widget-1", It.IsAny<VersionOptions>())).ReturnsAsync(Widget);
            ContentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(Validation);
            ContentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).ReturnsAsync(true);
            ContentManager
                .Setup(manager => manager.NewAsync(It.IsAny<string>()))
                .ReturnsAsync((string contentType) => new ContentItem { ContentItemId = "new-" + contentType, ContentType = contentType });

            var properties = new JsonObject
            {
                ["Banner"] = JsonNode.Parse("""{"ContentItemId":"banner-1","ContentType":"Banner","FlowPart":{"Widgets":[{"ContentItemId":"nested-1","ContentType":"Template"}]}}"""),
            };

            Site = Mock.Of<ISite>(site => site.Properties == properties);
            SiteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(Site);
            SiteService.Setup(service => service.LoadSiteSettingsAsync()).ReturnsAsync(Site);

            var factory = new Mock<IDeploymentStepFactory>();
            factory.SetupGet(step => step.Name).Returns("AllLayersDeploymentStep");
            factory.Setup(step => step.Create()).Returns(new LayersStep());

            var deploymentManager = new Mock<IDeploymentManager>();
            deploymentManager
                .Setup(manager => manager.ExecuteDeploymentPlanAsync(It.IsAny<DeploymentPlan>(), It.IsAny<DeploymentPlanResult>()))
                .Callback((DeploymentPlan _, DeploymentPlanResult result) => result.Steps.Add(new JsonObject
                {
                    ["name"] = "Layers",
                    ["Layers"] = new JsonArray(new JsonObject { ["Name"] = "Always" }),
                }))
                .Returns(Task.CompletedTask);

            var services = AgentToolTestContext.CreateServices(authorize: authorize);

            services.AddSingleton(ContentManager.Object);
            services.AddSingleton(contentDefinitionManager.Object);
            services.AddSingleton(SiteService.Object);
            services.AddSingleton(factory.Object);
            services.AddSingleton(deploymentManager.Object);
            services.AddSingleton(new ContentItemPreparationService(
                ContentManager.Object,
                contentDefinitionManager.Object,
                [],
                Options.Create(new DocumentJsonSerializerOptions())));

            Services = services.BuildServiceProvider();
        }

        public ContentItem Widget { get; }

        public ISite Site { get; }

        public ContentValidateResult Validation { get; } = new();

        public Mock<IContentManager> ContentManager { get; } = new();

        public Mock<ISiteService> SiteService { get; } = new();

        public ServiceProvider Services { get; }

        public FakeAuthorizationService Authorization => Services.GetRequiredService<FakeAuthorizationService>();

        public void VerifyNoWidgetSaved()
        {
            ContentManager.Verify(manager => manager.GetAsync("widget-1", It.Is<VersionOptions>(options => options.IsDraftRequired)), Times.Never);
            ContentManager.Verify(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()), Times.Never);
            ContentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
            ContentManager.Verify(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>()), Times.Never);
            ContentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
        }
    }

    private sealed class LayersStep : DeploymentStep
    {
    }
}
