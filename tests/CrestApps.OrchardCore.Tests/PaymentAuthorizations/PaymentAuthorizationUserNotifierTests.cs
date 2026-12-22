using System.Security.Claims;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Infrastructure;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Notifications.Services;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using YesSql;

namespace CrestApps.OrchardCore.Tests.PaymentAuthorizations;

/// <summary>
/// A copy sent as a notification isn't sent again by e-mail when the person can read it, and is when they can't. It runs on
/// Orchard Core's own notification service, which counts only what it sent, never what it kept in the notification center.
/// </summary>
public sealed class PaymentAuthorizationUserNotifierTests
{
    [Theory]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    public async Task ANotification_CountsWhenItWasSentOrCanBeReadOnTheSite(bool hasMethod, bool canOpenCenter, bool expected)
    {
        // Arrange
        var user = new User { UserId = "user-1" };
        var users = new Mock<IUserService>();
        users.Setup(service => service.GetUserByUniqueIdAsync("user-1")).ReturnsAsync(user);
        var principals = new Mock<IUserClaimsPrincipalFactory<IUser>>();
        principals.Setup(factory => factory.CreateAsync(user)).ReturnsAsync(new ClaimsPrincipal());
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(canOpenCenter ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        var method = new Mock<INotificationMethodProvider>();
        method.SetupGet(provider => provider.Method).Returns("Email");
        method.SetupGet(provider => provider.Name).Returns(new LocalizedString("Email", "Email"));
        method.Setup(provider => provider.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
        var session = new Mock<ISession>();
        var notifications = new NotificationService(
            new NotificationMethodProviderAccessor(hasMethod ? [method.Object] : [], Options.Create(new NotificationTypeOptions())),
            [],
            NullLogger<NotificationService>.Instance,
            session.Object,
            Mock.Of<IClock>());

        // Act
        var notified = await new PaymentAuthorizationUserNotifier(notifications, users.Object, principals.Object, authorization.Object).NotifyAsync(
            new PaymentAuthorizationRecipient("user-1", "payer@example.com", CanOpen: true),
            new PaymentAuthorization { ItemId = "authorization-1" },
            new PaymentAuthorizationMessage("Your copy", ["Thank you."], "The text.", Url: null, "See it"),
            TestContext.Current.CancellationToken);

        // Assert: it is kept on the site every time.
        Assert.Equal(expected, notified);
        Assert.Contains(session.Invocations, invocation => invocation.Arguments.Any(argument => argument is Notification));
    }
}
