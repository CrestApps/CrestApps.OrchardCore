using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// The tools that create, change, clone, publish, unpublish and delete a content item check no permission: whoever may
/// chat with the profile that includes them can use them, so a caller who is not signed in and a caller who holds no
/// permission get the same result as anyone else.
/// </summary>
public sealed class ContentToolCallerTests
{
    private const string ItemId = "item-1";

    public static TheoryData<string> ItemTools => new()
    {
        DeleteContentTool.TheName,
        UnpublishContentTool.TheName,
        PublishContentTool.TheName,
        CloneContentTool.TheName,
    };

    [Theory]
    [MemberData(nameof(ItemTools))]
    public async Task InvokeAsync_WhenNobodyIsSignedInAndNoPermissionIsGranted_RunsTheAction(string toolName)
    {
        // Arrange
        var contentItem = new ContentItem { ContentItemId = ItemId, Latest = true, Published = true };
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(ItemId, It.IsAny<VersionOptions>())).ReturnsAsync(contentItem);
        contentManager.Setup(manager => manager.CloneAsync(contentItem)).ReturnsAsync(new ContentItem { ContentItemId = "clone-1" });
        contentManager.Setup(manager => manager.PublishAsync(contentItem)).ReturnsAsync(true);
        using var services = CreateServices(contentManager.Object, signedIn: false, authorize: (_, _) => false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(Create(toolName), services, new() { ["contentItemId"] = ItemId });

        // Assert
        Assert.StartsWith("Content item was successfully", result, StringComparison.Ordinal);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Fact]
    public async Task PublishContentItem_WhenTheCallerHoldsNoPermission_PublishesTheDraft()
    {
        // Arrange
        var draft = new ContentItem { ContentItemId = ItemId, Latest = true, Published = false };
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.PublishAsync(draft)).ReturnsAsync(true);
        contentManager.Setup(manager => manager.GetAsync(ItemId, It.IsAny<VersionOptions>())).ReturnsAsync(draft);
        using var services = CreateServices(contentManager.Object, authorize: (_, _) => false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new PublishContentTool(), services, new() { ["contentItemId"] = ItemId });

        // Assert
        Assert.Equal("Content item was successfully published", result);
        contentManager.Verify(manager => manager.PublishAsync(draft), Times.Once);
    }

    [Fact]
    public async Task DeleteContentItem_WhenNobodyIsSignedIn_RemovesTheItem()
    {
        // Arrange
        var contentItem = new ContentItem { ContentItemId = ItemId, Latest = true, Published = true };
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(ItemId, It.IsAny<VersionOptions>())).ReturnsAsync(contentItem);
        using var services = CreateServices(contentManager.Object, signedIn: false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteContentTool(), services, new() { ["contentItemId"] = ItemId });

        // Assert
        Assert.Equal("Content item was successfully deleted", result);
        contentManager.Verify(manager => manager.RemoveAsync(contentItem), Times.Once);
    }

    [Fact]
    public async Task CreateOrUpdateContentItem_WhenNobodyIsSignedIn_ChecksThePayload()
    {
        // Arrange: the payload is refused, so the tool stops before anything is saved.
        var contentManager = new Mock<IContentManager>();
        using var services = CreateServices(contentManager.Object, signedIn: false, authorize: (_, _) => false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new CreateOrUpdateContentTool(), services, NewArticle(isDraft: false));

        // Assert
        Assert.StartsWith("The provided content item JSON could not be mapped completely.", result, StringComparison.Ordinal);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Fact]
    public async Task CreateOrUpdateContentItem_SavingADraftWhenTheCallerHoldsNoPermission_ChecksThePayload()
    {
        // Arrange: the payload is refused, so the tool stops before anything is saved.
        var contentManager = new Mock<IContentManager>();
        using var services = CreateServices(contentManager.Object, authorize: (_, _) => false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new CreateOrUpdateContentTool(), services, NewArticle(isDraft: true));

        // Assert
        Assert.StartsWith("The provided content item JSON could not be mapped completely.", result, StringComparison.Ordinal);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            DeleteContentTool.TheName => new DeleteContentTool(),
            UnpublishContentTool.TheName => new UnpublishContentTool(),
            PublishContentTool.TheName => new PublishContentTool(),
            CloneContentTool.TheName => new CloneContentTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "The test does not know this tool."),
        };

    private static Dictionary<string, object> NewArticle(bool isDraft)
        => new()
        {
            ["contentItem"] = """{ "ContentType": "Article" }""",
            ["isDraft"] = isDraft,
        };

    private static ServiceProvider CreateServices(IContentManager contentManager, bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync("Article")).ReturnsAsync(new ContentTypeDefinition("Article", "Article"));

        services.AddLogging();
        services.AddSingleton(contentManager);
        services.AddSingleton(definitions.Object);
        services.AddSingleton<IContentItemPayloadAssistanceService>(new RefusingPayloadAssistanceService());

        return services.BuildServiceProvider();
    }

    // Refuses every payload, so a call stops before anything is saved.
    private sealed class RefusingPayloadAssistanceService : IContentItemPayloadAssistanceService
    {
        public ValueTask<ContentItemPayloadValidationResult> ValidateAsync(
            ContentTypeDefinition contentDefinition,
            JsonNode inputNode,
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new ContentItemPayloadValidationResult(false, ["The payload was refused."], [], "Use the schema."));

        public ValueTask<string> GetGuidanceAsync(
            ContentTypeDefinition contentDefinition,
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult("Use the schema.");
    }
}
