using System.Globalization;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Core.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Notifications;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Skills;

/// <summary>
/// Certificates people add themselves: a reviewer checks or turns them down (with a reason the holder is told), and the
/// holder of every certificate, whatever recorded it, hears before it expires and when it expired.
/// </summary>
public sealed class CertificateSubmissionTests
{
    private static readonly SkillSubject _ana = SkillSubject.User("ana");

    [Fact]
    public async Task RejectAsync_TurnsDownAPendingCertificate_KeepsTheReason_AndTellsTheObservers()
    {
        // Arrange
        var observer = new RecordingRecordObserver();
        await using var harness = await SkillsTestHarness.CreateAsync(services => services.AddSingleton<ICertificationRecordObserver>(observer));
        var firstAid = await harness.AddCertificationAsync("First aid");
        var record = await SkillsTests.SaveRecordAsync(harness, _ana, firstAid.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);

        // Act
        var result = await harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().RejectAsync(record.ItemId, "reviewer", "  The copy is unreadable.  "));
        var saved = await FindAsync(harness, record.ItemId);

        // Assert
        Assert.True(result.Succeeded, string.Join("; ", result.Errors));
        Assert.Equal(CertificationStatus.Rejected, saved.Status);
        Assert.Equal("The copy is unreadable.", saved.RejectedReason);
        Assert.Equal("reviewer", saved.RejectedBy);
        Assert.Equal(SkillsTestHarness.Now, saved.RejectedUtc);
        Assert.False(saved.IsValidOn(SkillsTestHarness.Today));
        Assert.Equal([$"rejected:{record.ItemId}:First aid"], observer.Events);
    }

    [Fact]
    public async Task RejectAsync_NeedsAReason_AndACertificateWaitingForACheck()
    {
        // Arrange
        var observer = new RecordingRecordObserver();
        await using var harness = await SkillsTestHarness.CreateAsync(services => services.AddSingleton<ICertificationRecordObserver>(observer));
        var firstAid = await harness.AddCertificationAsync("First aid");
        var pending = await SkillsTests.SaveRecordAsync(harness, _ana, firstAid.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);
        var valid = await SkillsTests.SaveRecordAsync(harness, _ana, firstAid.ItemId, SkillsTestHarness.Today, CertificationStatus.Valid);

        // Act
        var withoutReason = await harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().RejectAsync(pending.ItemId, "reviewer", " "));
        var notPending = await harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().RejectAsync(valid.ItemId, "reviewer", "Wrong card."));

        // Assert
        Assert.False(withoutReason.Succeeded);
        Assert.False(notPending.Succeeded);
        Assert.Equal(CertificationStatus.Pending, (await FindAsync(harness, pending.ItemId)).Status);
        Assert.Equal(CertificationStatus.Valid, (await FindAsync(harness, valid.ItemId)).Status);
        Assert.Empty(observer.Events);
    }

    [Fact]
    public async Task VerifyAsync_TellsTheObservers_OnlyWhenTheCertificateBecomesValid()
    {
        // Arrange
        var observer = new RecordingRecordObserver();
        await using var harness = await SkillsTestHarness.CreateAsync(services => services.AddSingleton<ICertificationRecordObserver>(observer));
        var firstAid = await harness.AddCertificationAsync("First aid");
        var record = await SkillsTests.SaveRecordAsync(harness, _ana, firstAid.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);

        // Act
        await harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().VerifyAsync(record.ItemId, "reviewer"));
        await harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().VerifyAsync(record.ItemId, "reviewer"));

        // Assert
        Assert.Equal([$"verified:{record.ItemId}:First aid"], observer.Events);
        Assert.Equal(CertificationStatus.Valid, (await FindAsync(harness, record.ItemId)).Status);
    }

    [Fact]
    public async Task DailyCheck_TellsTheHolderOfAHandRecordedCertificate_BeforeItExpires_AndWhenItExpired()
    {
        // Arrange
        var (notifications, sent) = Notifications();
        await using var harness = await SkillsTestHarness.CreateAsync(services => AddNotifier(services, notifications));
        var firstAid = await harness.AddCertificationAsync("First aid", certification => certification.ReminderDays = [30]);

        // Recorded by hand: no source, as a certificate a coach adds or an administrator types in.
        var record = await SkillsTests.SaveRecordAsync(harness, _ana, firstAid.ItemId, SkillsTestHarness.Today.AddYears(-2), CertificationStatus.Valid, SkillsTestHarness.Today.AddDays(20));

        // Act
        await RunDailyAsync(harness, SkillsTestHarness.Today);
        await RunDailyAsync(harness, SkillsTestHarness.Today.AddDays(21));

        // Assert
        Assert.Null(record.Source);
        Assert.Collection(
            sent,
            expiring =>
            {
                Assert.Equal("ana", expiring.UserName);
                Assert.Equal(SkillsConstants.NotificationTypes.CertificateExpiring, expiring.Message.Type);
                Assert.Equal(record.ItemId, expiring.Message.ReferenceId);
                Assert.Equal("~/skills/certificates", expiring.Message.Url);
                Assert.Contains("First aid", expiring.Message.Subject, StringComparison.Ordinal);
                Assert.Contains(SkillsTestHarness.Today.AddDays(20).ToString("D", CultureInfo.CurrentCulture), expiring.Message.TextBody, StringComparison.Ordinal);
            },
            expired =>
            {
                Assert.Equal("ana", expired.UserName);
                Assert.Equal(SkillsConstants.NotificationTypes.CertificateExpired, expired.Message.Type);
                Assert.Equal(record.ItemId, expired.Message.ReferenceId);
            });
    }

    [Fact]
    public async Task ARejectedCertificate_TellsItsHolder_WhyWithAnEncodedSummary()
    {
        // Arrange
        var (notifications, sent) = Notifications();
        await using var harness = await SkillsTestHarness.CreateAsync(services => AddNotifier(services, notifications));
        var firstAid = await harness.AddCertificationAsync("First aid");
        var record = await SkillsTests.SaveRecordAsync(harness, _ana, firstAid.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);

        // Act
        await harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().RejectAsync(record.ItemId, "reviewer", "Expired <b>card</b>"));

        // Assert
        var notice = Assert.Single(sent);
        Assert.Equal("ana", notice.UserName);
        Assert.Equal(SkillsConstants.NotificationTypes.CertificateRejected, notice.Message.Type);
        Assert.Contains("Expired <b>card</b>", notice.Message.TextBody, StringComparison.Ordinal);
        Assert.Contains("Expired &lt;b&gt;card&lt;/b&gt;", notice.Message.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>", notice.Message.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheNotices_ReachTheUserLinkedToAStaffMember_WhoHoldsTheCertificate()
    {
        // Arrange
        var (notifications, sent) = Notifications();
        var links = new Mock<ISkillSubjectLinkProvider>();

        links.Setup(provider => provider.GetLinkedSubjectsAsync(SkillSubject.Staff("ben-staff"), It.IsAny<CancellationToken>()))
            .ReturnsAsync([SkillSubject.User("ben")]);

        await using var harness = await SkillsTestHarness.CreateAsync(services =>
        {
            AddNotifier(services, notifications);
            services.AddSingleton(links.Object);
        });
        var firstAid = await harness.AddCertificationAsync("First aid");
        var record = await SkillsTests.SaveRecordAsync(harness, SkillSubject.Staff("ben-staff"), firstAid.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);

        // Act
        await harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().VerifyAsync(record.ItemId, "reviewer"));

        // Assert
        var notice = Assert.Single(sent);
        Assert.Equal("ben", notice.UserName);
        Assert.Equal(SkillsConstants.NotificationTypes.CertificateVerified, notice.Message.Type);
    }

    [Fact]
    public void EachKindOfHolderNotice_IsARegisteredNotificationType_WithANameAndADescription()
    {
        // Arrange
        var services = new ServiceCollection();
        string[] expected =
        [
            SkillsConstants.NotificationTypes.CertificateVerified,
            SkillsConstants.NotificationTypes.CertificateRejected,
            SkillsConstants.NotificationTypes.CertificateExpiring,
            SkillsConstants.NotificationTypes.CertificateExpired,
        ];

        // Act
        new SkillsNotificationsStartup().ConfigureServices(services);
        var types = services.BuildServiceProvider().GetRequiredService<IOptions<NotificationTypeOptions>>().Value.Types;

        // Assert
        Assert.Equal(expected.Order(StringComparer.Ordinal), types.Keys.Order(StringComparer.Ordinal));

        foreach (var name in expected)
        {
            Assert.NotNull(types[name].DisplayName);
            Assert.NotNull(types[name].Description);
            Assert.True(name.Length <= 64, $"The notification type '{name}' is longer than the 64 characters Notifications stores.");
        }
    }

    [Fact]
    public void LearningCertifications_LeavesTheExpiryNoticeToSkills_SoTheHolderHearsOnce()
    {
        Assert.False(typeof(ICertificationExpiryObserver).IsAssignableFrom(typeof(CertificationNotificationObserver)));
    }

    [Fact]
    public void AddingYourOwnCertificates_IsGivenToSignedInPeople_ByDefault()
    {
        var stereotypes = new SkillsPermissionsProvider().GetDefaultStereotypes();

        var authenticated = Assert.Single(stereotypes, stereotype => stereotype.Name == "Authenticated");
        Assert.Equal([SkillsPermissions.SubmitOwnCertificates], authenticated.Permissions);
    }

    private static void AddNotifier(IServiceCollection services, INotificationService notifications)
    {
        var users = new Mock<UserManager<IUser>>(new Mock<IUserStore<IUser>>().Object, null, null, null, null, null, null, null, null);

        foreach (var name in new[] { "ana", "ben" })
        {
            var user = Mock.Of<IUser>(value => value.UserName == name);

            users.Setup(manager => manager.FindByIdAsync(name)).ReturnsAsync(user);
        }

        services.AddSingleton(users.Object);
        services.AddSingleton(notifications);
        services.AddScoped<CertificateHolderUsers>();
        services.AddScoped<CertificateHolderNotifier>();
        services.AddScoped<ICertificationRecordObserver>(provider => provider.GetRequiredService<CertificateHolderNotifier>());
        services.AddScoped<ICertificationExpiryObserver>(provider => provider.GetRequiredService<CertificateHolderNotifier>());
    }

    private static (INotificationService Service, List<(string UserName, INotificationMessage Message)> Sent) Notifications()
    {
        var sent = new List<(string, INotificationMessage)>();
        var service = new Mock<INotificationService>();

        service.Setup(notifications => notifications.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<object, INotificationMessage, CancellationToken>((user, message, _) => sent.Add((((IUser)user).UserName, message)))
            .ReturnsAsync(new NotificationSendResult());

        return (service.Object, sent);
    }

    private static Task<CertificationRecord> FindAsync(SkillsTestHarness harness, string id)
    {
        return harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().FindByIdAsync(id), commit: false);
    }

    private static Task RunDailyAsync(SkillsTestHarness harness, DateOnly today)
    {
        return harness.RunAsync(services => services.GetRequiredService<SkillsDailyCheck>().RunAsync(today));
    }

    private sealed class RecordingRecordObserver : ICertificationRecordObserver
    {
        public List<string> Events { get; } = [];

        public Task VerifiedAsync(CertificationRecordContext context, CancellationToken cancellationToken = default)
        {
            Events.Add($"verified:{context.Record.ItemId}:{context.Certification?.Name}");

            return Task.CompletedTask;
        }

        public Task RejectedAsync(CertificationRecordContext context, CancellationToken cancellationToken = default)
        {
            Events.Add($"rejected:{context.Record.ItemId}:{context.Certification?.Name}");

            return Task.CompletedTask;
        }
    }
}
