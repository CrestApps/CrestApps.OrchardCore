using System.Security.Claims;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// A preview shows the drafts of a list only to a designer who may preview each of them.
/// </summary>
public sealed class ThemeWaitingListItemsTests
{
    [Fact]
    public async Task ADesignerWhoMayNotPreviewADraft_GetsItsPublishedVersion_OrNothing()
    {
        // Arrange: one published item, one that changed since, one that never was published, and one of the designer's own.
        var published = new ContentItem { ContentItemId = "latte", DisplayText = "Latte", Published = true };
        var changed = new ContentItem { ContentItemId = "mocha", DisplayText = "Iced mocha" };
        var secret = new ContentItem { ContentItemId = "secret", DisplayText = "Secret" };
        var own = new ContentItem { ContentItemId = "own", DisplayText = "Own" };
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(user, It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object resource, IEnumerable<IAuthorizationRequirement> requirements) =>
                ReferenceEquals(resource, own) && requirements.OfType<PermissionRequirement>().Single().Permission.Name == CommonPermissions.PreviewContent.Name
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());
        var contentManager = new Mock<IContentManager>();
        contentManager
            .Setup(manager => manager.GetAsync("mocha", It.IsAny<VersionOptions>()))
            .ReturnsAsync(new ContentItem { ContentItemId = "mocha", DisplayText = "Mocha", Published = true });
        var items = new ThemeWaitingListItems(
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } },
            authorization.Object,
            contentManager.Object,
            rendering: null);

        // Act
        var shown = await items.FilterAsync([published, changed, secret, own]);

        // Assert
        Assert.Equal(["Latte", "Mocha", "Own"], shown.Select(item => item.DisplayText));
    }
}
