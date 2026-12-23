using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Users;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The owner on an account's team is told when the hours of its agreement pass a share, and when a renewal fails, in words
/// that are true on the day they are told.
/// </summary>
public sealed class AgreementAccountManagerNotifierTests
{
    private readonly IUser _manager = Mock.Of<IUser>();
    private readonly List<(object User, INotificationMessage Message)> _sent = [];

    [Fact]
    public async Task TheAccountsManager_IsToldWhenTheHoursPassAShare()
    {
        // Arrange
        await using var services = CreateServices(new DateOnly(2027, 6, 1));

        // Act
        await CreateNotifier(services).OnHoursUsedAsync(CreateAgreement(), 80, new AgreementBalance { CoveredMinutes = 600, UsedMinutes = 510 }, TestContext.Current.CancellationToken);

        // Assert
        var (to, message) = Assert.Single(_sent);
        Assert.Same(_manager, to);
        Assert.Equal("Contoso has used 80% of the hours of agreement SA-00001", message.Subject);
        Assert.Equal(AgreementsConstants.NotificationTypes.Hours, message.Type);
        Assert.Equal("gold", message.ReferenceId);
        Assert.Equal("~/Admin/agreements/edit/gold", message.Url);
    }

    [Theory]
    [InlineData("2027-12-15", AgreementStatus.Active, false)]
    [InlineData("2027-12-31", AgreementStatus.Active, false)]
    [InlineData("2028-01-01", AgreementStatus.Active, true)]
    [InlineData("2027-12-31", AgreementStatus.Expired, true)]
    public async Task AFailedRenewal_SaysThatTheAgreementEnded_OnlyOnceItDid(string today, AgreementStatus status, bool isOver)
    {
        // Arrange
        await using var services = CreateServices(DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture));
        var agreement = CreateAgreement();
        agreement.Status = status;

        // Act
        await CreateNotifier(services).OnRenewalFailedAsync(agreement, "the proposal wasn't sent.", TestContext.Current.CancellationToken);

        // Assert
        var message = Assert.Single(_sent).Message;
        Assert.Equal(isOver, message.Subject.Contains("ended", StringComparison.Ordinal));
        Assert.Equal(isOver, message.TextBody.Contains("ended", StringComparison.Ordinal));
        Assert.Equal(!isOver, message.Subject.Contains("isn't renewed yet", StringComparison.Ordinal));
        Assert.Contains("the proposal wasn't sent.", message.TextBody, StringComparison.Ordinal);
    }

    private static Agreement CreateAgreement()
        => new() { ItemId = "gold", Number = "SA-00001", Name = "Gold support", AccountId = "contoso", Status = AgreementStatus.Active, StartDate = new DateOnly(2027, 1, 1), EndDate = new DateOnly(2027, 12, 31) };

    private static AgreementAccountManagerNotifier CreateNotifier(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<AgreementAccountManagerNotifier>(services);

    // Contoso's account team names staff member s1, who signs in as user u1.
    private ServiceProvider CreateServices(DateOnly today)
    {
        var account = new ContentItem { ContentItemId = "contoso", ContentType = "Account", DisplayText = "Contoso" };
        account.Apply(new AccountTeamPart { OwnerStaffId = "s1" });
        var contents = new Mock<IContentManager>();
        contents.Setup(manager => manager.GetAsync("contoso", It.IsAny<VersionOptions>())).ReturnsAsync(account);
        var staff = new Mock<IStaffDirectory>();
        staff.Setup(directory => directory.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, StaffMember> { ["s1"] = new StaffMember { ItemId = "s1", UserId = "u1" } });
        var users = new Mock<IUserService>();
        users.Setup(service => service.GetUserByUniqueIdAsync("u1")).ReturnsAsync(_manager);
        var notifications = new Mock<INotificationService>();
        notifications.Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback((object to, INotificationMessage message, CancellationToken _) => _sent.Add((to, message)))
            .Returns(Task.FromResult(default(NotificationSendResult)));

        return new ServiceCollection()
            .Configure<AdminOptions>(_ => { })
            .AddSingleton(contents.Object)
            .AddSingleton(staff.Object)
            .AddSingleton(users.Object)
            .AddSingleton(notifications.Object)
            .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == today.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)))
            .AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>))
            .BuildServiceProvider();
    }
}
