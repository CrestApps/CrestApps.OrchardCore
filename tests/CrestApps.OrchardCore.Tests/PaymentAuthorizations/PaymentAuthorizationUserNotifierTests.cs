using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using Moq;
using OrchardCore.Notifications;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Tests.PaymentAuthorizations;

/// <summary>
/// A notification counts as the payer's copy only when it reached them; otherwise the copy goes by e-mail.
/// </summary>
public sealed class PaymentAuthorizationUserNotifierTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task ANotification_CountsOnlyWhenItReachedTheUser(int reached, bool expected)
    {
        // Arrange: someone who turned every kind of notification off is reached in no way.
        var users = new Mock<IUserService>();
        users.Setup(service => service.GetUserByUniqueIdAsync("user-1")).ReturnsAsync(new User { UserId = "user-1" });
        var notifications = new Mock<INotificationService>();
        notifications
            .Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NotificationSendResult { SuccessfulCount = reached });

        // Act
        var notified = await new PaymentAuthorizationUserNotifier(notifications.Object, users.Object).NotifyAsync(
            new PaymentAuthorizationRecipient("user-1", "payer@example.com", CanOpen: true),
            new PaymentAuthorization { ItemId = "authorization-1" },
            new PaymentAuthorizationMessage("Your copy", ["Thank you."], "The text.", Url: null, "See it"),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, notified);
    }
}
