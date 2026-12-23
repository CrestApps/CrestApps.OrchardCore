using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Identity;
using Moq;
using OrchardCore.Notifications;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// Notices of follow-ups: a site user gets a notification of the kind's type, anyone else an e-mail.
/// </summary>
public sealed class FollowUpNoticeSenderTests
{
    private readonly Mock<INotificationService> _notifications = new();
    private readonly Mock<UserManager<IUser>> _users = new(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
    private readonly Mock<IPartyDirectory> _parties = new();
    private readonly Mock<ITemplatedEmailSender> _emails = new();

    [Fact]
    public async Task Send_ToAUser_IsANotificationOfTheKindsType_AndNoEmail()
    {
        // Arrange
        var user = Mock.Of<IUser>();
        _users.Setup(manager => manager.FindByIdAsync("user-1")).ReturnsAsync(user);

        // Act
        var sent = await SendAsync(new PartyRef(PartyKinds.User, "user-1"));

        // Assert
        Assert.True(sent);
        _notifications.Verify(service => service.SendAsync(
            user,
            It.Is<INotificationMessage>(message => message.Type == FollowUpsConstants.NotificationType("TestFollowUp") && message.Subject == "Your proposal"),
            It.IsAny<CancellationToken>()), Times.Once);
        _emails.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Send_ToAnotherParty_IsAnEmail_AndNoNotification()
    {
        // Arrange
        _parties.Setup(directory => directory.GetContactInfoAsync(It.IsAny<PartyRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ContactInfo { Name = "Contoso", Email = "customer@example.com" });
        _emails.Setup(sender => sender.SendAsync(It.IsAny<TemplatedEmail>(), It.IsAny<Func<CancellationToken, Task<TemplatedEmailContent>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var sent = await SendAsync(new PartyRef("Contact", "contact-1"));

        // Assert
        Assert.True(sent);
        _emails.Verify(sender => sender.SendAsync(
            It.Is<TemplatedEmail>(email => email.To == "customer@example.com" && email.Kind == FollowUpsConstants.EmailKind("TestFollowUp")),
            It.IsAny<Func<CancellationToken, Task<TemplatedEmailContent>>>(),
            It.IsAny<CancellationToken>()), Times.Once);
        _notifications.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not an address")]
    public async Task Send_ReportsThatNobodyWasReached_WithoutAnAddress(string email)
    {
        // Arrange
        _parties.Setup(directory => directory.GetContactInfoAsync(It.IsAny<PartyRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ContactInfo { Name = "Contoso", Email = email });

        // Act
        var sent = await SendAsync(new PartyRef("Contact", "contact-1"));

        // Assert
        Assert.False(sent);
        _emails.VerifyNoOtherCalls();
    }

    private Task<bool> SendAsync(PartyRef recipient)
        => new FollowUpNoticeSender([_notifications.Object], [_users.Object], [_parties.Object], [_emails.Object]).SendAsync(new FollowUpNotice
        {
            FollowUp = new FollowUp
            {
                ItemId = "follow-up-1",
                Kind = "TestFollowUp",
                Subject = new RecordRef("Estimate", "est-1"),
                Recipient = recipient,
            },
            Subject = "Your proposal",
            Text = "Do you have any questions?",
        }, TestContext.Current.CancellationToken);
}
