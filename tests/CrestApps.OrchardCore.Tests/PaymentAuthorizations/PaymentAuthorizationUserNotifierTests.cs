using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using Moq;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Tests.PaymentAuthorizations;

/// <summary>
/// Someone who has an account is notified with a short text, since it can go out as a text message. That the e-mail with the
/// whole text goes out as well is a test of the integration suite, whose site has Notifications on.
/// </summary>
public sealed class PaymentAuthorizationUserNotifierTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AUserWhoExists_IsNotifiedWithAShortTextAndTheLink(bool exists)
    {
        // Arrange
        var users = new Mock<IUserService>();
        users.Setup(service => service.GetUserByUniqueIdAsync("user-1")).ReturnsAsync(exists ? new User { UserId = "user-1" } : null);
        INotificationMessage sent = null;
        var notifications = new Mock<INotificationService>();
        notifications
            .Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback((object _, INotificationMessage message, CancellationToken _) => sent = message)
            .ReturnsAsync(() => null);

        // Act
        var notified = await new PaymentAuthorizationUserNotifier(notifications.Object, users.Object).NotifyAsync(
            new PaymentAuthorizationRecipient("user-1", "payer@example.com", CanOpen: true),
            new PaymentAuthorization { ItemId = "authorization-1" },
            new PaymentAuthorizationMessage("Your copy", ["Thank you.", "If nobody agreed to it, tell us."], "The text.", "https://contoso.example/mine", "See it", "You signed", "You signed it."),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(exists, notified);
        Assert.Equal(exists ? "You signed it. https://contoso.example/mine" : null, sent?.TextBody);

        // The person may have chosen to get notifications by e-mail, beside the e-mail with the text.
        Assert.Equal(exists ? "You signed" : null, sent?.Subject);
    }
}
