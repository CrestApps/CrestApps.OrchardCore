using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// Content the AI creates is owned by the tool's caller only when that caller is the person of the request: work that
/// runs as a service identity or a visitor, such as a post-session task a staff member's click started, never makes
/// that staff member the owner.
/// </summary>
public sealed class CreateOrUpdateContentOwnerTests
{
    private static readonly ClaimsPrincipal _staff = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff-1")], "Identity.Application"));

    [Fact]
    public void ThePersonOfTheRequest_OwnsWhatTheyCreate()
        => Assert.True(CreateOrUpdateContentTool.IsTheRequestsPerson(AIToolCaller.FromPrincipal(_staff), _staff));

    [Fact]
    public void AServiceIdentityOrAVisitor_NeverMakesTheStaffMemberTheOwner()
    {
        Assert.False(CreateOrUpdateContentTool.IsTheRequestsPerson(AIToolCaller.FromPrincipal(AIServiceIdentity.CreatePrincipal("post-session")), _staff));
        Assert.False(CreateOrUpdateContentTool.IsTheRequestsPerson(AIToolCaller.FromPrincipal(null), _staff));
    }

    [Fact]
    public async Task TheModelNamesAnOwner_OnlyForACallerWhoMayChangeTheOwner()
    {
        // Arrange: the editor may edit the item and its owner; the post-session identity may only edit it.
        var editor = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "editor-1")], "Identity.Application"));
        var service = AIServiceIdentity.CreatePrincipal("post-session");
        var item = new ContentItem { ContentItemId = "item-1", ContentType = "Article" };

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements) =>
            {
                var permission = requirements.OfType<PermissionRequirement>().Single().Permission;
                var granted = ReferenceEquals(user, editor) ||
                    ReferenceEquals(user, service) && permission.Name == CommonPermissions.EditContent.Name;

                return granted ? AuthorizationResult.Success() : AuthorizationResult.Failed();
            });

        await using var provider = new ServiceCollection().AddSingleton(authorization.Object).BuildServiceProvider();

        // Act and Assert
        Assert.True(await CreateOrUpdateContentTool.MayChangeOwnerAsync(provider, editor, item));
        Assert.False(await CreateOrUpdateContentTool.MayChangeOwnerAsync(provider, service, item));
        Assert.False(await CreateOrUpdateContentTool.MayChangeOwnerAsync(provider, null, item));
    }
}
