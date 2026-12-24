using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Seo.AI;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Seo;

/// <summary>
/// The rule of the SEO Expert's draft tools: the caller must be allowed to edit the content item the call names.
/// </summary>
public sealed class EditSeoContentItemPolicyTests
{
    private static readonly ContentItem _page = new() { ContentItemId = "page-1", ContentType = "Page" };

    [Fact]
    public async Task AuthorizeAsync_CallerMayEditTheItem_AllowsAndHandsTheItemToTheTool()
    {
        // Arrange
        var policy = CreatePolicy((permission, resource) => permission == CommonPermissions.EditContent && resource == _page);

        // Act
        var decision = await policy.AuthorizeAsync(CreateContext("page-1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Same(_page, decision.Record);
    }

    [Fact]
    public async Task AuthorizeAsync_CallerMayNotEditTheItem_RefusesLikeForAMissingItem()
    {
        // Arrange
        var policy = CreatePolicy((_, _) => false);

        // Act
        var notAllowed = await policy.AuthorizeAsync(CreateContext("page-1"), TestContext.Current.CancellationToken);
        var missing = await policy.AuthorizeAsync(CreateContext("nothing"), TestContext.Current.CancellationToken);

        // Assert: a refusal never tells which items exist.
        Assert.False(notAllowed.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace("page-1", "nothing", StringComparison.Ordinal), missing.Reason);
    }

    [Fact]
    public async Task AuthorizeAsync_NoContentItemId_Refuses()
    {
        // Arrange
        var policy = CreatePolicy((_, _) => true);

        // Act
        var decision = await policy.AuthorizeAsync(CreateContext(null), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Contains("contentItemId", decision.Reason, StringComparison.Ordinal);
    }

    private static EditSeoContentItemPolicy CreatePolicy(Func<Permission, object, bool> authorize)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize).BuildServiceProvider();
        var contentManager = new Mock<IContentManager>();
        contentManager
            .Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions _) => id == _page.ContentItemId ? _page : null);

        return new EditSeoContentItemPolicy(services.GetRequiredService<IAuthorizationService>(), contentManager.Object, Mock.Of<IContentDefinitionManager>());
    }

    private static AIToolAccessContext CreateContext(string contentItemId)
    {
        return new AIToolAccessContext(
            AIToolAccessTestServices.Register<UpdateSeoMetadataTool>(UpdateSeoMetadataTool.TheName, builder => builder.RequirePolicy<EditSeoContentItemPolicy>()),
            new ClaimsPrincipal(new ClaimsIdentity("test")),
            new AIFunctionArguments { ["contentItemId"] = contentItemId },
            new ServiceCollection().BuildServiceProvider());
    }
}
