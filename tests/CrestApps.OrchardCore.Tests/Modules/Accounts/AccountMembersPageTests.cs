using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Controllers;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Modules.Accounts;

/// <summary>
/// On the storefront members page (<c>/account/members</c>) an account admin changes a member's role and removes
/// members of their own account, and the account always keeps an admin.
/// </summary>
public sealed class AccountMembersPageTests
{
    private readonly Dictionary<string, ContentItem> _accounts = new(StringComparer.Ordinal);
    private readonly Mock<IContentManager> _contentManager = new();
    private readonly Mock<IAccountMemberService> _members = new();
    private readonly List<(NotifyType Type, string Message)> _notices = [];

    public AccountMembersPageTests()
    {
        AddAccount("acme", ("ada-id", AccountMemberRole.Admin), ("bob-id", AccountMemberRole.Member));
        AddAccount("globex", ("gus-id", AccountMemberRole.Admin), ("gail-id", AccountMemberRole.Member));

        _contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions _) => id is not null && _accounts.TryGetValue(id, out var account) ? account : null);
        _contentManager.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>())).Returns(Task.CompletedTask);

        _members.Setup(service => service.FindAccountAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => _accounts.Values.FirstOrDefault(account => Members(account).Any(member => member.UserId == userId)));
        _members.Setup(service => service.FindOtherAccountIdAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, string exceptId, CancellationToken _) => _accounts.Values
                .Where(account => Members(account).Any(member => member.UserId == userId))
                .Select(account => account.ContentItemId)
                .FirstOrDefault(id => !string.Equals(id, exceptId, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AnAdmin_MakesAMemberAnAdmin()
    {
        var result = await Controller("ada-id").ChangeRole("bob-id", AccountMemberRole.Admin);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(AccountMemberRole.Admin, Member("acme", "bob-id").Role);
    }

    [Fact]
    public async Task TheOnlyAdmin_CannotStepDown()
    {
        var result = await Controller("ada-id").ChangeRole("ada-id", AccountMemberRole.Member);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(AccountMemberRole.Admin, Member("acme", "ada-id").Role);
        Assert.Contains(_notices, notice => notice.Type == NotifyType.Error);
    }

    [Fact]
    public async Task AnAdmin_StepsDown_WhenAnotherAdminStays()
    {
        SetRole("acme", "bob-id", AccountMemberRole.Admin);

        await Controller("ada-id").ChangeRole("ada-id", AccountMemberRole.Member);

        Assert.Equal(AccountMemberRole.Member, Member("acme", "ada-id").Role);
    }

    [Fact]
    public async Task AnAdmin_RemovesAMember()
    {
        var result = await Controller("ada-id").Remove("bob-id");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.DoesNotContain(Members(_accounts["acme"]), member => member.UserId == "bob-id");
    }

    [Fact]
    public async Task TheOnlyAdmin_CannotBeRemoved()
    {
        await Controller("ada-id").Remove("ada-id");

        Assert.Contains(Members(_accounts["acme"]), member => member.UserId == "ada-id");
        Assert.Contains(_notices, notice => notice.Type == NotifyType.Error);
    }

    [Fact]
    public async Task AMemberWhoIsNotAnAdmin_IsForbidden()
    {
        Assert.IsType<ForbidResult>(await Controller("bob-id").ChangeRole("ada-id", AccountMemberRole.Member));
        Assert.IsType<ForbidResult>(await Controller("bob-id").Remove("ada-id"));
        Assert.Equal(AccountMemberRole.Admin, Member("acme", "ada-id").Role);
    }

    [Fact]
    public async Task AnAdmin_CannotTouchTheMembersOfAnotherAccount()
    {
        Assert.IsType<ForbidResult>(await Controller("ada-id").ChangeRole("gail-id", AccountMemberRole.Admin));
        Assert.IsType<ForbidResult>(await Controller("ada-id").Remove("gus-id"));
        Assert.Equal(AccountMemberRole.Member, Member("globex", "gail-id").Role);
        Assert.Contains(Members(_accounts["globex"]), member => member.UserId == "gus-id");
    }

    [Fact]
    public async Task ARoleThatDoesNotBind_IsRefused_AndDemotesNobody()
    {
        SetRole("acme", "bob-id", AccountMemberRole.Admin);
        var controller = Controller("ada-id");
        controller.ModelState.AddModelError("role", "The value 'Owner' is not valid.");

        var result = await controller.ChangeRole("bob-id", default);

        Assert.IsType<BadRequestResult>(result);
        Assert.Equal(AccountMemberRole.Admin, Member("acme", "bob-id").Role);
    }

    private AccountInvitationsController Controller(string userId)
    {
        var notifier = new Mock<INotifier>();
        notifier.Setup(value => value.AddAsync(It.IsAny<NotifyType>(), It.IsAny<LocalizedHtmlString>()))
            .Callback((NotifyType type, LocalizedHtmlString message) => _notices.Add((type, message?.Name)))
            .Returns(ValueTask.CompletedTask);

        var htmlLocalizer = new Mock<IHtmlLocalizer<AccountInvitationsController>>();
        htmlLocalizer.Setup(localizer => localizer[It.IsAny<string>(), It.IsAny<object[]>()])
            .Returns((string name, object[] _) => new LocalizedHtmlString(name, name));
        htmlLocalizer.Setup(localizer => localizer[It.IsAny<string>()])
            .Returns((string name) => new LocalizedHtmlString(name, name));

        var services = new ServiceCollection()
            .AddSingleton(new UserAccountMembershipService(_members.Object, _contentManager.Object))
            .BuildServiceProvider();

        return new AccountInvitationsController(
            Mock.Of<IAccountInvitationService>(),
            _members.Object,
            _contentManager.Object,
            notifier.Object,
            Mock.Of<IClock>(),
            new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null).Object,
            htmlLocalizer.Object,
            Mock.Of<IStringLocalizer<AccountInvitationsController>>())
        {
            Url = Mock.Of<IUrlHelper>(),
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "Test")),
                    RequestServices = services,
                },
            },
        };
    }

    private void AddAccount(string id, params (string UserId, AccountMemberRole Role)[] members)
    {
        var account = new ContentItem { ContentItemId = id, ContentItemVersionId = id + "-v1", ContentType = "Account", DisplayText = id, Published = true, Latest = true };

        account.Alter<AccountMembersPart>(part => part.Members = [.. members.Select(member => new AccountMember
        {
            UserId = member.UserId,
            UserName = member.UserId.Replace("-id", string.Empty, StringComparison.Ordinal),
            Role = member.Role,
        })]);

        _accounts[id] = account;
    }

    private void SetRole(string accountId, string userId, AccountMemberRole role)
        => _accounts[accountId].Alter<AccountMembersPart>(part => part.Members.Single(member => member.UserId == userId).Role = role);

    private AccountMember Member(string accountId, string userId)
        => Members(_accounts[accountId]).Single(member => member.UserId == userId);

    private static List<AccountMember> Members(ContentItem account)
        => account.TryGet<AccountMembersPart>(out var part) ? part.Members ?? [] : [];
}
