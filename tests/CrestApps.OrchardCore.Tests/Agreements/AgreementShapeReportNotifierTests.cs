using System.Globalization;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Localization;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The agreements' upgrade steps tell administrators only when an upgrade changed agreements or needs a look, in plain
/// words; a run that changed nothing, such as on a new site, tells nobody.
/// </summary>
public sealed class AgreementShapeReportNotifierTests
{
    [Fact]
    public async Task NothingRead_NotifiesNobody()
    {
        var (notifier, sent) = Create();

        await notifier.ReportedAsync(new AgreementShapeStepResult
        {
            Step = AgreementShapeReportNotifier.TicketCoverageStep,
            Verified = true,
            Summary = "0 agreements read, 0 written",
        }, TestContext.Current.CancellationToken);

        Assert.Empty(sent);
    }

    [Fact]
    public async Task VerifiedRunThatWroteNothing_NotifiesNobody()
    {
        var (notifier, sent) = Create();

        await notifier.ReportedAsync(new AgreementShapeStepResult
        {
            Step = AgreementShapeReportNotifier.EntitlementsStep,
            Verified = true,
            Read = 12,
        }, TestContext.Current.CancellationToken);

        Assert.Empty(sent);
    }

    [Fact]
    public async Task UnverifiedRunOnASiteWithoutAgreements_NotifiesNobody()
    {
        var (notifier, sent) = Create();

        await notifier.ReportedAsync(new AgreementShapeStepResult
        {
            Step = AgreementShapeReportNotifier.EntitlementsStep,
            Verified = false,
        }, TestContext.Current.CancellationToken);

        Assert.Empty(sent);
    }

    [Fact]
    public async Task WrittenAgreements_TellAdministratorsInPlainWords()
    {
        var (notifier, sent) = Create();

        await notifier.ReportedAsync(new AgreementShapeStepResult
        {
            Step = AgreementShapeReportNotifier.TicketCoverageStep,
            Verified = true,
            Read = 5,
            Written = 3,
            Summary = "5 agreements read, 3 written",
        }, TestContext.Current.CancellationToken);

        var message = Assert.Single(sent);
        Assert.Equal("3 agreements were upgraded", message.Subject);
        Assert.Contains("ticket terms", message.TextBody, StringComparison.Ordinal);
        Assert.DoesNotContain(AgreementShapeReportNotifier.TicketCoverageStep, message.Subject + message.TextBody, StringComparison.Ordinal);
        Assert.DoesNotContain("migration", message.Subject + message.TextBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Differences_AskForALook()
    {
        var (notifier, sent) = Create();

        await notifier.ReportedAsync(new AgreementShapeStepResult
        {
            Step = AgreementShapeReportNotifier.EntitlementsStep,
            Verified = false,
            Read = 4,
            Written = 4,
            Different = 1,
        }, TestContext.Current.CancellationToken);

        var message = Assert.Single(sent);
        Assert.Equal("Some agreements need a look after a site update", message.Subject);
        Assert.Contains("site log", message.TextBody, StringComparison.Ordinal);
    }

    internal static (AgreementShapeReportNotifier Notifier, List<NotificationMessage> Sent) Create()
    {
        var admin = Mock.Of<IUser>();
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        users.Setup(manager => manager.GetUsersInRoleAsync(It.IsAny<string>())).ReturnsAsync([admin]);

        var sent = new List<NotificationMessage>();
        var notifications = new Mock<INotificationService>();
        notifications
            .Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<object, INotificationMessage, CancellationToken>((_, message, _) => sent.Add((NotificationMessage)message))
            .Returns(Task.FromResult<NotificationSendResult>(default));

        return (new AgreementShapeReportNotifier(users.Object, notifications.Object, new PluralLocalizer()), sent);
    }

    private sealed class PluralLocalizer : IStringLocalizer<AgreementShapeReportNotifier>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
        {
            get
            {
                if (arguments.Length > 0 && arguments[0] is PluralizationArgument plural)
                {
                    var form = plural.Count == 1 ? plural.Forms[0] : plural.Forms[^1];

                    return new LocalizedString(name, string.Format(CultureInfo.InvariantCulture, form, [plural.Count, .. plural.Arguments ?? []]));
                }

                return new LocalizedString(name, string.Format(CultureInfo.InvariantCulture, name, arguments.Select(argument => argument is LocalizedString text ? text.Value : argument).ToArray()));
            }
        }

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
