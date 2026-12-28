using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Admin;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// The notice of a stopped OAuth sign-in reaches everyone who may manage the addresses, once, with a link to the address
/// and a registered notification type.
/// </summary>
public sealed class EmailOAuthAlertsTests
{
    [Fact]
    public async Task SignInDisabledAsync_NotifiesThePeopleWhoManageAddresses_WithALinkToTheAddress()
    {
        // Arrange
        var sent = new List<(string UserId, NotificationMessage Message)>();
        var notifications = new Mock<INotificationService>();
        notifications.Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback((object user, INotificationMessage message, CancellationToken _) => sent.Add((((User)user).UserId, (NotificationMessage)message)))
            .ReturnsAsync(new NotificationSendResult());

        var admin = new User { UserId = "admin-id" };
        var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        userManager.Setup(manager => manager.GetUsersInRoleAsync("Administrator")).ReturnsAsync([admin]);
        userManager.Setup(manager => manager.GetUsersInRoleAsync("Desk manager")).ReturnsAsync([new User { UserId = "manager-id" }, admin]);
        userManager.Setup(manager => manager.GetUsersInRoleAsync("Editor")).ReturnsAsync([new User { UserId = "editor-id" }]);
        userManager.Setup(manager => manager.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).UserId);

        var roleService = new Mock<IRoleService>();
        roleService.Setup(service => service.GetRolesAsync()).ReturnsAsync(
        [
            new Role { RoleName = "Desk manager", RoleClaims = [new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = OmnichannelConstants.Permissions.ManageChannelEndpoints.Name }] },
            new Role { RoleName = "Editor", RoleClaims = [new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = "EditContent" }] },
        ]);

        using var services = new ServiceCollection()
            .AddSingleton(userManager.Object)
            .AddSingleton(roleService.Object)
            .BuildServiceProvider();

        // Act
        await Alerts([notifications.Object], services).SignInDisabledAsync("address-1", "invalid_grant", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["admin-id", "manager-id"], sent.Select(entry => entry.UserId).Order(StringComparer.Ordinal));
        Assert.All(sent, entry =>
        {
            Assert.Equal(EmailOAuthAlerts.NotificationType, entry.Message.Type);
            Assert.Equal("address-1", entry.Message.ReferenceId);
            Assert.Equal("~/Manage/omnichannel/channel-endpoints/edit/address-1", entry.Message.Url);
            Assert.Contains("support@contoso.com", entry.Message.Subject, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task SignInDisabledAsync_WithNotificationsOff_DoesNothing()
    {
        using var services = new ServiceCollection().BuildServiceProvider();

        var exception = await Record.ExceptionAsync(() => Alerts([], services).SignInDisabledAsync("address-1", "invalid_grant", TestContext.Current.CancellationToken));

        Assert.Null(exception);
    }

    [Fact]
    public void TheNotice_IsARegisteredNotificationType()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new OAuthNotificationsStartup().ConfigureServices(services);

        // Assert
        using var provider = services.BuildServiceProvider();
        var type = provider.GetRequiredService<IOptions<NotificationTypeOptions>>().Value.Types[EmailOAuthAlerts.NotificationType];
        Assert.NotNull(type.DisplayName);
        Assert.NotNull(type.Description);
    }

    private static EmailOAuthAlerts Alerts(IEnumerable<INotificationService> notifications, IServiceProvider services)
    {
        var endpoints = new Mock<IOmnichannelChannelEndpointManager>();
        endpoints.Setup(manager => manager.FindByIdAsync("address-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OmnichannelChannelEndpoint { ItemId = "address-1", Value = "support@contoso.com" });

        return new EmailOAuthAlerts(
            endpoints.Object,
            notifications,
            services,
            Options.Create(new AdminOptions { AdminUrlPrefix = "Manage" }),
            new PassThroughStringLocalizer<EmailOAuthAlerts>());
    }
}
