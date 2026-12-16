using System.Security.Claims;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Marketplace.Handlers;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;

namespace CrestApps.OrchardCore.Tests.Marketplace;

/// <summary>
/// The vendor a product is sold for is who its sales' earnings are paid to. The editor lets only a marketplace manager
/// change it; the content API and imports went around the editor. The handler now holds every path to that rule (<see cref="Contents.ProtectedPartSaveTests"/>
/// saves items through the whole content pipeline).
/// </summary>
public sealed class VendorPartHandlerTests
{
    [Fact]
    public async Task AUserWhoDoesntManageTheMarketplace_CantChangeTheVendor_OutsideTheEditor()
    {
        // Arrange
        var (handler, item) = Create(managesMarketplace: false);

        await handler.LoadedAsync(new LoadContentContext(item));
        item.Alter<VendorPart>(part => part.VendorId = "vendor-2");

        var context = new ValidateContentContext(item);

        // Act
        await handler.ValidatingAsync(context);

        // Assert
        Assert.False(context.ContentValidateResult.Succeeded);
    }

    [Fact]
    public async Task AChatThatGoesOnWithoutItsRequest_IsHeldToTheSameRule()
    {
        // Arrange: the browser disconnected, so there is no request, and the chat hub still names its caller.
        var (handler, item) = Create(managesMarketplace: false, fromChat: true);

        await handler.LoadedAsync(new LoadContentContext(item));
        item.Alter<VendorPart>(part => part.VendorId = "vendor-2");

        var context = new ValidateContentContext(item);

        // Act
        await handler.ValidatingAsync(context);

        // Assert
        Assert.False(context.ContentValidateResult.Succeeded);
    }

    [Fact]
    public async Task AMarketplaceManager_CanChangeTheVendor()
    {
        // Arrange
        var (handler, item) = Create(managesMarketplace: true);

        await handler.LoadedAsync(new LoadContentContext(item));
        item.Alter<VendorPart>(part => part.VendorId = "vendor-2");

        var context = new ValidateContentContext(item);

        // Act
        await handler.ValidatingAsync(context);

        // Assert
        Assert.True(context.ContentValidateResult.Succeeded);
    }

    [Fact]
    public async Task AnEditThatLeavesTheVendor_IsNotRefused()
    {
        // Arrange
        var (handler, item) = Create(managesMarketplace: false);

        await handler.LoadedAsync(new LoadContentContext(item));

        var context = new ValidateContentContext(item);

        // Act
        await handler.ValidatingAsync(context);

        // Assert
        Assert.True(context.ContentValidateResult.Succeeded);
    }

    private static (VendorPartHandler Handler, ContentItem Item) Create(bool managesMarketplace, bool fromChat = false)
    {
        var item = new ContentItem { Id = 1, ContentItemId = "product-1", ContentType = "Product", Latest = true };
        item.Alter<VendorPart>(part => part.VendorId = "vendor-1");

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "test"));

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(managesMarketplace ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        var handler = new VendorPartHandler(
            Mock.Of<global::YesSql.ISession>(),
            new HttpContextAccessor { HttpContext = fromChat ? null : new DefaultHttpContext { User = user } },
            fromChat ? [Mock.Of<IUserAccessor>(accessor => accessor.User == user)] : [],
            new Lazy<IAuthorizationService>(authorization.Object),
            NullLogger<VendorPartHandler>.Instance,
            new PassThroughStringLocalizer<VendorPartHandler>());

        return (handler, item);
    }
}
