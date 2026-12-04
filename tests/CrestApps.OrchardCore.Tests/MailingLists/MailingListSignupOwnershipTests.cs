using System.Net;
using System.Security.Claims;
using System.Text;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.MailingLists.SignupWidget;
using CrestApps.OrchardCore.PublicForms;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules.Services;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// A member belongs to the signed-in account that signed it up only when the account proves the address: otherwise a
/// visitor who signs up someone else's address would take that person's membership into their own personal-data
/// export or erasure.
/// </summary>
public sealed class MailingListSignupOwnershipTests
{
    private const string UserId = "user-1";

    private readonly List<MailingListSubscribeRequest> _requests = [];

    [Fact]
    public async Task ASignedInVisitor_WhoSignsUpAnotherAddress_IsNotLinkedToTheMember()
    {
        // Arrange: the account's own address is sam@example.com.
        var controller = Controller(accountEmail: "sam@example.com");

        // Act
        await controller.Subscribe("widget-1", "ann@example.com", name: null, listIds: null, returnUrl: null);

        // Assert
        var request = Assert.Single(_requests);

        Assert.Null(request.UserId);
        Assert.False(request.EmailVerifiedByAccount);
    }

    [Fact]
    public async Task ASignedInVisitor_WhoSignsUpTheirOwnConfirmedAddress_IsLinkedToTheMember()
    {
        // Arrange
        var controller = Controller(accountEmail: "sam@example.com");

        // Act
        await controller.Subscribe("widget-1", "Sam@Example.com", name: null, listIds: null, returnUrl: null);

        // Assert
        var request = Assert.Single(_requests);

        Assert.Equal(UserId, request.UserId);
        Assert.True(request.EmailVerifiedByAccount);
    }

    [Fact]
    public async Task TheWidgetsSignUpPlace_GoesWithTheSignUp_AndWinsOverAPostedOne()
    {
        // Arrange
        var controller = Controller(accountEmail: "sam@example.com", widgetSourceName: "footer");

        // Act
        await controller.Subscribe("widget-1", "ann@example.com", name: null, listIds: null, returnUrl: null, source: "blog");

        // Assert
        Assert.Equal("footer", Assert.Single(_requests).SourceName);
    }

    [Fact]
    public async Task APostedSignUpPlace_GoesWithTheSignUp_WhenTheWidgetNamesNone()
    {
        // Arrange
        var controller = Controller(accountEmail: "sam@example.com");

        // Act
        await controller.Subscribe("widget-1", "ann@example.com", name: null, listIds: null, returnUrl: null, source: "blog");

        // Assert
        Assert.Equal("blog", Assert.Single(_requests).SourceName);
    }

    [Fact]
    public async Task APostedSignUpPlace_IsKeptAsAShortSlug()
    {
        // Arrange: anyone can post the place, so it is kept only as a short slug.
        var controller = Controller(accountEmail: "sam@example.com");

        // Act
        await controller.Subscribe("widget-1", "ann@example.com", name: null, listIds: null, returnUrl: null, source: " Spring <b>Sale</b>! " + new string('x', 200));

        // Assert
        var sourceName = Assert.Single(_requests).SourceName;
        Assert.Matches("^[a-z0-9-]{1,50}$", sourceName);
        Assert.StartsWith("spring-b-sale-b-", sourceName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSignUpKeepsTheVisitorsAddress_AsOrchardCoreResolvesIt_NotTheProxys()
    {
        // Arrange: the connection comes from a reverse proxy; Orchard Core's accessor gives the visitor's address.
        var controller = Controller(accountEmail: "sam@example.com");
        controller.HttpContext.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");

        // Act
        await controller.Subscribe("widget-1", "ann@example.com", name: null, listIds: null, returnUrl: null);

        // Assert
        Assert.Equal("203.0.113.9", Assert.Single(_requests).ClientAddress);
    }

    private MailingListSignupController Controller(string accountEmail, string widgetSourceName = null)
    {
        var widget = new ContentItem { ContentItemId = "widget-1", ContentType = "MailingListSignup" };
        widget.Apply(new MailingListSignupPart { ListIds = ["list-1"], SourceName = widgetSourceName });

        var contentManager = new Mock<IContentManager>();
        contentManager
            .Setup(manager => manager.GetAsync("widget-1", It.Is<VersionOptions>(options => options.IsPublished)))
            .ReturnsAsync(widget);

        var lists = new Mock<IMailingListManager>();
        lists
            .Setup(manager => manager.FindByIdAsync("list-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MailingList { ItemId = "list-1", IsEnabled = true });

        var members = new Mock<IMailingListMemberService>();
        members
            .Setup(service => service.SubscribeAsync(It.IsAny<MailingListSubscribeRequest>(), It.IsAny<CancellationToken>()))
            .Callback<MailingListSubscribeRequest, CancellationToken>((request, _) => _requests.Add(request))
            .ReturnsAsync(new MailingListSubscribeResult { Outcome = MailingListSubscribeOutcome.ConfirmationSent });

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        // The signed-in account, with a confirmed address.
        var user = Mock.Of<IUser>();
        var users = new Mock<UserManager<IUser>>(new Mock<IUserStore<IUser>>().Object, null, null, null, null, null, null, null, null);
        users.Setup(manager => manager.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(user);
        users.Setup(manager => manager.IsEmailConfirmedAsync(user)).ReturnsAsync(true);
        users.Setup(manager => manager.GetEmailAsync(user)).ReturnsAsync(accountEmail);

        var services = new ServiceCollection();
        services.AddSingleton(users.Object);

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider(),
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId)], "Test")),
        };

        httpContext.Request.Method = HttpMethods.Post;
        httpContext.Request.ContentType = "application/x-www-form-urlencoded";
        httpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(PublicFormTrap.FieldName + "="));
        httpContext.Request.Headers.Accept = "application/json";

        var url = new Mock<IUrlHelper>();
        url.Setup(helper => helper.Content(It.IsAny<string>())).Returns("/");

        return new MailingListSignupController(
            contentManager.Object,
            lists.Object,
            members.Object,
            [],
            authorization.Object,
            Mock.Of<IClientIPAddressAccessor>(accessor => accessor.GetIPAddressAsync() == Task.FromResult(IPAddress.Parse("203.0.113.9"))),
            new SlugService(),
            NullLogger<MailingListSignupController>.Instance,
            new PassThroughStringLocalizer<MailingListSignupController>())
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            Url = url.Object,
        };
    }
}
