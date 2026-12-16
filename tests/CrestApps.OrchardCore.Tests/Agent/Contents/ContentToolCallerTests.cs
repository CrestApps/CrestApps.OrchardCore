using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// The tools that create, change, clone, publish, unpublish and delete a content item act for the person in the chat:
/// each asks for the permission the same action of the Content Items page asks for, on the same item, and changes
/// nothing when it refuses.
/// </summary>
public sealed class ContentToolCallerTests
{
    private const string ItemId = "item-1";

    public static TheoryData<string, string> ItemTools => new()
    {
        { DeleteContentTool.TheName, "DeleteContent" },
        { UnpublishContentTool.TheName, "PublishContent" },
        { PublishContentTool.TheName, "PublishContent" },
        { CloneContentTool.TheName, "CloneContent" },
    };

    [Theory]
    [MemberData(nameof(ItemTools))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_RefusesWithoutLookingTheItemUp(string toolName, string permission)
    {
        // Arrange
        _ = permission;

        var contentManager = new Mock<IContentManager>(MockBehavior.Strict);
        using var services = CreateServices(contentManager.Object, signedIn: false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(Create(toolName), services, new() { ["contentItemId"] = ItemId });

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
        contentManager.VerifyNoOtherCalls();
    }

    [Theory]
    [MemberData(nameof(ItemTools))]
    public async Task InvokeAsync_WhenTheCallerLacksThePermissionOnTheItem_RefusesAndChangesNothing(string toolName, string permission)
    {
        // Arrange
        var contentItem = new ContentItem { ContentItemId = ItemId, Latest = true, Published = true };
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(ItemId, It.IsAny<VersionOptions>())).ReturnsAsync(contentItem);
        using var services = CreateServices(contentManager.Object, authorize: (asked, _) => asked.Name != permission);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(Create(toolName), services, new() { ["contentItemId"] = ItemId });

        // Assert
        var check = Assert.Single(services.GetRequiredService<FakeAuthorizationService>().Checks);

        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Equal(permission, check.Permission);
        Assert.Same(contentItem, check.Resource);
        contentManager.Verify(manager => manager.RemoveAsync(It.IsAny<ContentItem>()), Times.Never);
        contentManager.Verify(manager => manager.UnpublishAsync(It.IsAny<ContentItem>()), Times.Never);
        contentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
        contentManager.Verify(manager => manager.CloneAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task PublishContentItem_WhenTheCallerMayPublishTheItem_PublishesTheDraft()
    {
        // Arrange
        var draft = new ContentItem { ContentItemId = ItemId, Latest = true, Published = false };
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.PublishAsync(draft)).ReturnsAsync(true);
        contentManager.Setup(manager => manager.GetAsync(ItemId, It.IsAny<VersionOptions>())).ReturnsAsync(draft);
        using var services = CreateServices(contentManager.Object, authorize: (asked, _) => asked.Name == "PublishContent");

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new PublishContentTool(), services, new() { ["contentItemId"] = ItemId });

        // Assert
        Assert.Equal("Content item was successfully published", result);
        contentManager.Verify(manager => manager.PublishAsync(draft), Times.Once);
    }

    [Fact]
    public async Task CloneContentItem_WhenTheCallerMayCloneTheItem_ClonesIt()
    {
        // Arrange
        var contentItem = new ContentItem { ContentItemId = ItemId, Latest = true, Published = true };
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(ItemId, It.IsAny<VersionOptions>())).ReturnsAsync(contentItem);
        contentManager.Setup(manager => manager.CloneAsync(contentItem)).ReturnsAsync(new ContentItem { ContentItemId = "clone-1" });
        using var services = CreateServices(contentManager.Object, authorize: (asked, _) => asked.Name == "CloneContent");

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new CloneContentTool(), services, new() { ["contentItemId"] = ItemId });

        // Assert
        Assert.Equal("Content item was successfully cloned. The ContentItemId of the new contentItem is: clone-1", result);
    }

    [Fact]
    public async Task CreateOrUpdateContentItem_WhenNobodyIsSignedIn_RefusesBeforeReadingAnything()
    {
        // Arrange
        var contentManager = new Mock<IContentManager>(MockBehavior.Strict);
        using var services = CreateServices(contentManager.Object, signedIn: false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new CreateOrUpdateContentTool(), services, NewArticle(isDraft: true));

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
        contentManager.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CreateOrUpdateContentItem_ForANewItemWithoutEditContent_RefusesAndCreatesNothing()
    {
        // Arrange
        var contentManager = new Mock<IContentManager>();
        using var services = CreateServices(contentManager.Object, authorize: (asked, _) => asked.Name != "EditContent");

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new CreateOrUpdateContentTool(), services, NewArticle(isDraft: true));

        // Assert: as on the Create page, the check is made on an item of that type owned by the caller.
        var check = Assert.Single(services.GetRequiredService<FakeAuthorizationService>().Checks);
        var checkedItem = Assert.IsType<ContentItem>(check.Resource);

        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Equal("EditContent", check.Permission);
        Assert.Equal("Article", checkedItem.ContentType);
        Assert.Equal(AgentToolTestContext.UserId, checkedItem.Owner);
        contentManager.Verify(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()), Times.Never);
    }

    [Fact]
    public async Task CreateOrUpdateContentItem_PublishingANewItemWithoutPublishContent_RefusesAndCreatesNothing()
    {
        // Arrange
        var contentManager = new Mock<IContentManager>();
        using var services = CreateServices(contentManager.Object, authorize: (asked, _) => asked.Name != "PublishContent");

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new CreateOrUpdateContentTool(), services, NewArticle(isDraft: false));

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Equal(["EditContent", "PublishContent"], services.GetRequiredService<FakeAuthorizationService>().Checks.Select(check => check.Permission));
        contentManager.Verify(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()), Times.Never);
    }

    [Fact]
    public async Task CreateOrUpdateContentItem_SavingADraftWithoutPublishContent_IsNotRefused()
    {
        // Arrange: the payload is refused, so the tool stops right after the permission check.
        var contentManager = new Mock<IContentManager>();
        using var services = CreateServices(contentManager.Object, authorize: (asked, _) => asked.Name == "EditContent");

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new CreateOrUpdateContentTool(), services, NewArticle(isDraft: true));

        // Assert
        Assert.StartsWith("The provided content item JSON could not be mapped completely.", result, StringComparison.Ordinal);
        Assert.Equal(["EditContent"], services.GetRequiredService<FakeAuthorizationService>().Checks.Select(check => check.Permission));
    }

    [Fact]
    public async Task CreateOrUpdateContentItem_ForAnExistingItemWithoutEditContent_RefusesBeforeADraftIsMade()
    {
        // Arrange
        var latest = new ContentItem { ContentItemId = ItemId, ContentType = "Article", Latest = true, Published = true };
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(ItemId, It.Is<VersionOptions>(options => options != null && options.IsLatest))).ReturnsAsync(latest);
        using var services = CreateServices(contentManager.Object, authorize: (asked, _) => asked.Name != "EditContent");

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new CreateOrUpdateContentTool(), services, new()
        {
            ["contentItem"] = $$"""{ "ContentItemId": "{{ItemId}}", "ContentType": "Article" }""",
            ["isDraft"] = true,
        });

        // Assert: asking for a required draft would already queue a new version, so it must not be asked for.
        var check = Assert.Single(services.GetRequiredService<FakeAuthorizationService>().Checks);

        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Equal("EditContent", check.Permission);
        Assert.Same(latest, check.Resource);
        contentManager.Verify(manager => manager.GetAsync(ItemId, It.Is<VersionOptions>(options => options != null && options.IsDraftRequired)), Times.Never);
        contentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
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

    // Refuses every payload, so a call that gets past the permission check stops before anything is saved.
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
