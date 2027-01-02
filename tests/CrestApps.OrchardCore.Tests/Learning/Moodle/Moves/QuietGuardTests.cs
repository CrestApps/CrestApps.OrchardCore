using CrestApps.OrchardCore.Core.Emails;
using CrestApps.OrchardCore.Learning.Moodle.Quiet;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Email;
using OrchardCore.Infrastructure;
using OrchardCore.Notifications;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// What tells people about changes stays quiet while records are moved here, and only then.
/// </summary>
public sealed class QuietGuardTests
{
    [Fact]
    public async Task AnEmail_IsSentOnlyOutsideQuietWork()
    {
        // Arrange
        var inner = new Mock<IEmailService>();
        inner.Setup(service => service.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
        var service = new QuietEmailService(inner.Object, new StringLocalizer<QuietEmailService>(new SourceTextLocalizerFactory()));

        // Act
        Result during;

        using (QuietWork.Begin())
        {
            during = await service.SendAsync(new MailMessage(), cancellationToken: TestContext.Current.CancellationToken);
        }

        var after = await service.SendAsync(new MailMessage(), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.False(during.Succeeded);
        Assert.True(after.Succeeded);
        inner.Verify(mail => mail.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ANotificationAndAWorkflowEvent_GoNowhereDuringQuietWork()
    {
        // Arrange
        var notifications = new Mock<INotificationService>();
        var workflows = new Mock<IWorkflowManager>();

        // Act
        using (QuietWork.Begin())
        {
            await new QuietNotificationService(notifications.Object).SendAsync("user", Mock.Of<INotificationMessage>(), TestContext.Current.CancellationToken);
            Assert.Empty(await new QuietWorkflowManager(workflows.Object).TriggerEventAsync("UserCreatedEvent"));
        }

        // Assert
        notifications.VerifyNoOtherCalls();
        workflows.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task QuietWork_ReachesWhatItStarts_AndNothingElse()
    {
        // Act
        bool inside, started;

        using (QuietWork.Begin())
        {
            using (QuietWork.Begin())
            {
            }

            inside = QuietWork.IsActive;
            started = await Task.Run(() => QuietWork.IsActive, TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.True(inside);
        Assert.True(started);
        Assert.False(QuietWork.IsActive);
    }
}
