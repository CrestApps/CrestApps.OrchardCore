using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Seo.AI;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Seo;

/// <summary>
/// Who may call <c>getContentItemStructuredData</c>: whoever may view the published item, as on its page. An item that is
/// not published is checked on its latest version.
/// </summary>
public sealed class SeoToolAccessTests
{
    private const string PublishedId = "spring-sale";
    private const string DraftId = "summer-sale";

    private readonly ContentItem _published = new() { ContentItemId = PublishedId, ContentItemVersionId = "v1", ContentType = "Page", Published = true };
    private readonly ContentItem _newerDraft = new() { ContentItemId = PublishedId, ContentItemVersionId = "v2", ContentType = "Page", Latest = true };
    private readonly ContentItem _draft = new() { ContentItemId = DraftId, ContentItemVersionId = "v3", ContentType = "Page", Latest = true };

    [Fact]
    public async Task TheRule_NeedsToViewThePublishedVersion()
    {
        // Act & Assert
        Assert.True((await DecideAsync(PublishedId, (permission, resource) => permission.Name == "ViewContent" && ReferenceEquals(resource, _published))).IsAllowed);
        Assert.False((await DecideAsync(PublishedId, (permission, resource) => permission.Name == "ViewContent" && ReferenceEquals(resource, _newerDraft))).IsAllowed);
        Assert.False((await DecideAsync(PublishedId, (permission, _) => permission.Name != "ViewContent")).IsAllowed);
    }

    [Fact]
    public async Task AnItemThatIsNotPublished_NeedsToBeViewedInItsLatestVersion()
    {
        // Act & Assert
        Assert.True((await DecideAsync(DraftId, (_, resource) => ReferenceEquals(resource, _draft))).IsAllowed);
        Assert.False((await DecideAsync(DraftId, (_, _) => false)).IsAllowed);
    }

    [Fact]
    public async Task TheRefusal_IsTheSame_ForAnItemThatDoesNotExistAndOneTheCallerMayNotView()
    {
        // Act
        var notAllowed = await DecideAsync(PublishedId, (_, _) => false);
        var missing = await DecideAsync("nothing", (_, _) => true);

        // Assert
        Assert.False(missing.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace(PublishedId, "nothing", StringComparison.Ordinal), missing.Reason);
    }

    private async Task<AIToolAccessDecision> DecideAsync(string contentItemId, Func<Permission, object, bool> authorize)
    {
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(PublishedId, VersionOptions.Published)).ReturnsAsync(_published);
        contentManager.Setup(manager => manager.GetAsync(PublishedId, VersionOptions.Latest)).ReturnsAsync(_newerDraft);
        contentManager.Setup(manager => manager.GetAsync(DraftId, VersionOptions.Latest)).ReturnsAsync(_draft);

        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        services.AddSingleton(contentManager.Object);
        services.AddSingleton(Mock.Of<IContentDefinitionManager>());

        await using var provider = services.BuildServiceProvider();

        return await AIToolAccessTestServices.DecideAsync(GetContentItemStructuredDataTool.TheName, provider, new() { ["contentItemId"] = contentItemId });
    }
}
