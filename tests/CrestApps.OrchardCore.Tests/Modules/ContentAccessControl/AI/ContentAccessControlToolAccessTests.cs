using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.ContentAccessControl.AI;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.ContentAccessControl.AI;

/// <summary>
/// Who may call the content access tools: both check the permission to edit the latest version of the item, and publishing
/// new roles also the permission to publish it.
/// </summary>
public sealed class ContentAccessControlToolAccessTests
{
    private const string ItemId = "minutes";
    private const string Edit = "EditContent";
    private const string Publish = "PublishContent";

    private readonly ContentItem _published = new() { ContentItemId = ItemId, ContentItemVersionId = "v1", ContentType = "Minutes", Published = true };
    private readonly ContentItem _draft = new() { ContentItemId = ItemId, ContentItemVersionId = "v2", ContentType = "Minutes", Latest = true };

    [Theory]
    [InlineData(GetContentItemAccessRolesTool.TheName, null, Edit, true)]
    [InlineData(GetContentItemAccessRolesTool.TheName, null, Publish, false)]
    [InlineData(SetContentItemAccessRolesTool.TheName, null, "EditContent,PublishContent", true)]
    [InlineData(SetContentItemAccessRolesTool.TheName, null, Edit, false)]
    [InlineData(SetContentItemAccessRolesTool.TheName, false, Edit, false)]
    [InlineData(SetContentItemAccessRolesTool.TheName, true, Edit, true)]
    [InlineData(SetContentItemAccessRolesTool.TheName, true, Publish, false)]
    public async Task TheRule_NeedsToEditTheItem_AndToPublishItWhenTheRolesArePublished(string toolName, bool? saveAsDraft, string held, bool expected)
    {
        // Arrange
        var arguments = new Dictionary<string, object> { ["contentItemId"] = ItemId };

        if (saveAsDraft is not null)
        {
            arguments["saveAsDraft"] = saveAsDraft;
        }

        // Act: the permissions are granted on the latest version.
        var decision = await DecideAsync(toolName, arguments, _published, (permission, resource) =>
            held.Split(',').Contains(permission.Name, StringComparer.Ordinal) && ReferenceEquals(resource, _draft));

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task AnItemThatWasNeverPublished_NeedsNoPermissionToPublish()
    {
        // Act
        var decision = await DecideAsync(SetContentItemAccessRolesTool.TheName, new() { ["contentItemId"] = ItemId }, published: null, (permission, _) => permission.Name == Edit);

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Theory]
    [InlineData(GetContentItemAccessRolesTool.TheName)]
    [InlineData(SetContentItemAccessRolesTool.TheName)]
    public async Task TheRefusal_IsTheSame_ForAnItemThatDoesNotExistAndOneTheCallerMayNotEdit(string toolName)
    {
        // Act
        var notAllowed = await DecideAsync(toolName, new() { ["contentItemId"] = ItemId }, _published, (_, _) => false);
        var missing = await DecideAsync(toolName, new() { ["contentItemId"] = "nothing" }, _published, (_, _) => true);

        // Assert
        Assert.False(notAllowed.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace(ItemId, "nothing", StringComparison.Ordinal), missing.Reason);
    }

    private async Task<AIToolAccessDecision> DecideAsync(string toolName, Dictionary<string, object> arguments, ContentItem published, Func<Permission, object, bool> authorize)
    {
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(ItemId, VersionOptions.Latest)).ReturnsAsync(_draft);
        contentManager.Setup(manager => manager.GetAsync(ItemId, VersionOptions.Published)).ReturnsAsync(published);

        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        services.AddSingleton(contentManager.Object);
        services.AddSingleton(Mock.Of<IContentDefinitionManager>());

        await using var provider = services.BuildServiceProvider();

        return await AIToolAccessTestServices.DecideAsync(toolName, provider, arguments);
    }
}
