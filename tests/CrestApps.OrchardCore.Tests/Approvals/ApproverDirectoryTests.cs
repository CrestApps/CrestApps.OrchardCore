using System.Security.Claims;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Approvals;

/// <summary>
/// Who each approver rule names, and the notices approvers and requesters get in the notification center.
/// </summary>
public sealed class ApproverDirectoryTests
{
    private static readonly Permission _finance = new("ApproveFinance", global::OrchardCore.Localization.LocalizationSource.Create<ApproverDirectoryTests>("Approve finance"));

    [Fact]
    public async Task PermissionRule_NamesThoseTheAuthorizationServiceGrants()
    {
        // Arrange
        var directory = Directory(new ServiceCollection(), TestSecurity.Granting(_finance));
        var rule = new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = "ApproveFinance" };
        var unknown = new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = "Missing" };

        // Act + Assert
        Assert.True(await directory.IsNamedAsync(rule, new ApprovalRequest(), TestSecurity.User("pat"), TestContext.Current.CancellationToken));
        Assert.False(await directory.IsNamedAsync(unknown, new ApprovalRequest(), TestSecurity.User("pat"), TestContext.Current.CancellationToken));
        Assert.False(await directory.IsNamedAsync(rule, new ApprovalRequest(), new ClaimsPrincipal(), TestContext.Current.CancellationToken));
    }

    // Authorization follows a chain of implied permissions, so the people asked to approve must too.
    [Fact]
    public async Task PermissionRule_ListsTheRolesGrantedItThroughAChainOfPermissions()
    {
        // Arrange: a top permission implies a middle one, which implies the rule's own.
        var top = new Permission("ManageEverything", _finance.Description);
        var middle = new Permission("ManageFinance", _finance.Description, [top]);
        var own = new Permission("ApproveFinance", _finance.Description, [middle]);
        var permissions = new Mock<IPermissionProvider>();
        permissions.Setup(entry => entry.GetPermissionsAsync()).ReturnsAsync([own]);
        var roles = new Mock<IRoleService>();
        roles.Setup(service => service.GetRolesAsync()).ReturnsAsync(
        [
            new Role { RoleName = "Directors", RoleClaims = [RoleClaim.Create(top.Name)] },
            new Role { RoleName = "Visitors", RoleClaims = [RoleClaim.Create("ViewContent")] },
        ]);
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        users.Setup(manager => manager.GetUsersInRoleAsync(It.IsAny<string>()))
            .ReturnsAsync((string role) => role switch
            {
                "Directors" => [new User { UserId = "director", IsEnabled = true }],
                "Visitors" => [new User { UserId = "visitor", IsEnabled = true }],
                _ => [],
            });
        users.Setup(manager => manager.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).UserId);
        var services = new ServiceCollection().AddSingleton(roles.Object).AddSingleton(users.Object).BuildServiceProvider();
        var provider = new PermissionApproverRuleProvider(TestSecurity.Granting(), [permissions.Object], services);

        // Act
        var ids = await provider.GetUserIdsAsync(new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = own.Name }, new ApprovalRequest(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["director"], ids);
    }

    [Fact]
    public async Task RoleRule_NamesMembersOfTheRole()
    {
        // Arrange
        var directory = Directory(new ServiceCollection(), TestSecurity.Granting());
        var rule = new ApproverRule { Kind = ApproverRuleKinds.Role, Value = "Payroll" };
        var member = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "pat"), new Claim(ClaimTypes.NameIdentifier, "pat-id"), new Claim(ClaimTypes.Role, "Payroll")], "test"));

        // Act + Assert
        Assert.True(await directory.IsNamedAsync(rule, new ApprovalRequest(), member, TestContext.Current.CancellationToken));
        Assert.False(await directory.IsNamedAsync(rule, new ApprovalRequest(), TestSecurity.User("lee"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ManagerRule_NamesTheManagersUpTheChain_OfTheStaffMemberTheRequestIsAbout()
    {
        // Arrange
        var hierarchy = new Mock<IStaffHierarchy>();
        hierarchy.Setup(service => service.GetManagerChainAsync("staff-kim", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StaffMember { ItemId = "staff-pat", UserId = "pat-id" }, new StaffMember { ItemId = "staff-lee", UserId = "lee-id" }, new StaffMember { ItemId = "staff-none" }]);
        var services = new ServiceCollection().AddSingleton(hierarchy.Object);
        var directory = Directory(services, TestSecurity.Granting());
        var rule = new ApproverRule { Kind = ApproverRuleKinds.Manager };
        var request = new ApprovalRequest { SubjectStaffMemberId = "staff-kim" };

        // Act
        var named = await directory.IsNamedAsync(rule, request, TestSecurity.User("lee"), TestContext.Current.CancellationToken);
        var stranger = await directory.IsNamedAsync(rule, request, TestSecurity.User("sam"), TestContext.Current.CancellationToken);
        var ids = await directory.GetUserIdsAsync(rule, request, TestContext.Current.CancellationToken);
        var noSubject = await directory.GetUserIdsAsync(rule, new ApprovalRequest(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(named);
        Assert.False(stranger);
        Assert.Equal(["pat-id", "lee-id"], ids);
        Assert.Empty(noSubject);
    }

    [Fact]
    public async Task StaffRule_NamesTheUsersOfTheListedStaffMembers()
    {
        // Arrange
        var staff = new Mock<IStaffDirectory>();
        staff.Setup(service => service.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) => ids.ToDictionary(id => id, id => new StaffMember { ItemId = id, UserId = id.Replace("staff-", string.Empty, StringComparison.Ordinal) + "-id" }));
        var directory = Directory(new ServiceCollection().AddSingleton(staff.Object), TestSecurity.Granting());
        var rule = new ApproverRule { Kind = ApproverRuleKinds.Staff, Value = "staff-pat, staff-lee" };

        // Act + Assert
        Assert.True(await directory.IsNamedAsync(rule, new ApprovalRequest(), TestSecurity.User("lee"), TestContext.Current.CancellationToken));
        Assert.False(await directory.IsNamedAsync(rule, new ApprovalRequest(), TestSecurity.User("kim"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task NotificationObserver_AsksTheApprovers_ThenRemovesTheNotices_AndTellsTheRequester()
    {
        // Arrange
        var context = new ApprovalsTestContext();
        context.Policy();
        var sent = new List<(string UserId, NotificationMessage Message)>();
        var notifications = new Mock<INotificationService>();
        notifications.Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback((object user, INotificationMessage message, CancellationToken _) => sent.Add((((User)user).UserId, (NotificationMessage)message)))
            .ReturnsAsync(new NotificationSendResult());
        var manager = new Mock<INotificationManager>();
        var users = new Mock<IUserStore<IUser>>();
        users.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => new User { UserId = id, UserName = id.Replace("-id", string.Empty, StringComparison.Ordinal) });
        var services = new ServiceCollection()
            .AddSingleton(notifications.Object)
            .AddSingleton(manager.Object)
            .AddSingleton(new UserManager<IUser>(users.Object, null, null, null, null, null, null, null, null))
            .AddSingleton<CrestApps.OrchardCore.Approvals.Services.IApprovalService>(context.Service)
            .BuildServiceProvider();
        context.Observers.Add(new ApprovalNotificationObserver(services, RecipeRoundTrip.Localizer<ApprovalNotificationObserver>()));

        // Act
        var request = await context.RequestAsync(requester: "riley");
        var asked = sent.ToList();
        sent.Clear();
        await context.Service.DecideAsync(request, TestSecurity.User("pat"), ApprovalDecisionKind.Reject, "Missing hours", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["kim-id", "lee-id", "pat-id"], asked.Select(entry => entry.UserId));
        Assert.All(asked, entry =>
        {
            Assert.Equal(ApprovalsConstants.ApprovalNotificationType, entry.Message.Type);
            Assert.Equal(request.ItemId, entry.Message.ReferenceId);
            Assert.Equal("~/Admin/approvals/decide/" + request.ItemId, entry.Message.Url);
        });
        manager.Verify(service => service.DeleteAsync(It.Is<NotificationFilter>(filter => filter.Type == ApprovalsConstants.ApprovalNotificationType && filter.ReferenceId == request.ItemId), It.IsAny<CancellationToken>()), Times.Once);
        var told = Assert.Single(sent);
        Assert.Equal("riley-id", told.UserId);
        Assert.Equal(ApprovalsConstants.DecisionNotificationType, told.Message.Type);
        Assert.Contains("Missing hours", told.Message.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsersRule_NamesTheListedUsers()
    {
        // Arrange
        var directory = Directory(new ServiceCollection(), TestSecurity.Granting());
        var rule = new ApproverRule { Kind = ApproverRuleKinds.Users, Value = "pat-id, lee-id" };

        // Act + Assert
        Assert.True(await directory.IsNamedAsync(rule, new ApprovalRequest(), TestSecurity.User("lee"), TestContext.Current.CancellationToken));
        Assert.False(await directory.IsNamedAsync(rule, new ApprovalRequest(), TestSecurity.User("kim"), TestContext.Current.CancellationToken));
        Assert.Equal(["pat-id", "lee-id"], await directory.GetUserIdsAsync(rule, new ApprovalRequest(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ARuleWhoseProviderIsOff_NamesNobody_AndOnlyTheManagerDependsOnTheRequest()
    {
        // Arrange: Staff is off, so neither the manager nor the staff provider is registered.
        var directory = Directory(new ServiceCollection(), TestSecurity.Granting(_finance));
        var withStaff = Directory(new ServiceCollection().AddSingleton(new Mock<IStaffHierarchy>().Object).AddSingleton(new Mock<IStaffDirectory>().Object), TestSecurity.Granting(_finance));

        // Act + Assert
        Assert.False(await directory.IsNamedAsync(new ApproverRule { Kind = ApproverRuleKinds.Manager }, new ApprovalRequest { SubjectStaffMemberId = "staff-kim" }, TestSecurity.User("pat"), TestContext.Current.CancellationToken));
        Assert.False(await directory.IsNamedAsync(new ApproverRule { Kind = "ProjectLead", Value = "x" }, new ApprovalRequest(), TestSecurity.User("pat"), TestContext.Current.CancellationToken));
        Assert.True(withStaff.DependsOnRequest(new ApproverRule { Kind = ApproverRuleKinds.Manager }));
        Assert.False(withStaff.DependsOnRequest(new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = "ApproveFinance" }));
    }

    // The built-in providers; the manager and staff ones only when the Staff services are there, as with Staff on.
    private static ApproverDirectory Directory(IServiceCollection services, Microsoft.AspNetCore.Authorization.IAuthorizationService authorization)
    {
        var permissions = new Mock<IPermissionProvider>();
        permissions.Setup(entry => entry.GetPermissionsAsync()).ReturnsAsync([_finance]);

        var serviceProvider = services.BuildServiceProvider();
        var providers = new List<CrestApps.OrchardCore.Approvals.Services.IApproverRuleProvider>
        {
            new PermissionApproverRuleProvider(authorization, [permissions.Object], serviceProvider),
            new RoleApproverRuleProvider(serviceProvider),
            new UsersApproverRuleProvider(),
        };

        if (serviceProvider.GetService<IStaffHierarchy>() is { } hierarchy)
        {
            providers.Add(new CrestApps.OrchardCore.Approvals.Services.ManagerApproverRuleProvider(hierarchy));
        }

        if (serviceProvider.GetService<IStaffDirectory>() is { } staff)
        {
            providers.Add(new CrestApps.OrchardCore.Approvals.Services.StaffApproverRuleProvider(staff));
        }

        return new ApproverDirectory(providers);
    }
}
