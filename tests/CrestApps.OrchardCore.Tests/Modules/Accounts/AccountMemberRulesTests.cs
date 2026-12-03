using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.AspNetCore.Identity;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Accounts;

/// <summary>
/// The account members editor saves through <see cref="AccountMemberRules"/>. These tests pin what the editor did
/// before the rules moved there: a user is found by email, then by user name; an unknown user and a user of another
/// account are refused and nothing is saved; a user listed twice counts once; and a member keeps its contact.
/// </summary>
public sealed class AccountMemberRulesTests
{
    private readonly Mock<UserManager<IUser>> _users = new(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
    private readonly Mock<IAccountMemberService> _members = new();
    private readonly Mock<IContentManager> _contentManager = new();

    public AccountMemberRulesTests()
    {
        AddUser(new User { UserId = "jane-id", UserName = "jane", Email = "jane@example.com" });
        AddUser(new User { UserId = "bob-id", UserName = "bob", Email = "bob@example.com" });
        AddUser(new User { UserId = "kim-id", UserName = "kim", Email = "kim@example.com" });

        _members.Setup(service => service.FindOtherAccountIdAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string)null);
    }

    /// <summary>
    /// A user typed by email or by user name becomes a member with their stored user name, email and the role picked.
    /// </summary>
    [Fact]
    public async Task ResolveAsync_FindsUsersByEmailThenByUserName_WithTheirRoles()
    {
        // Arrange
        var part = Part("account-1");

        // Act
        var resolution = await ResolveAsync(part, (" jane@example.com ", AccountMemberRole.Admin), ("bob", AccountMemberRole.Member));

        // Assert
        Assert.Empty(resolution.Problems);
        Assert.Collection(
            resolution.Members,
            member =>
            {
                Assert.Equal("jane-id", member.UserId);
                Assert.Equal("jane", member.UserName);
                Assert.Equal("jane@example.com", member.Email);
                Assert.Equal(AccountMemberRole.Admin, member.Role);
            },
            member =>
            {
                Assert.Equal("bob-id", member.UserId);
                Assert.Equal(AccountMemberRole.Member, member.Role);
            });
        _users.Verify(manager => manager.FindByEmailAsync("jane@example.com"), Times.Once);
    }

    /// <summary>
    /// A user that does not exist is reported with the name as typed, trimmed, and is not a member.
    /// </summary>
    [Fact]
    public async Task ResolveAsync_ForAnUnknownUser_ReportsItAndAddsNoMember()
    {
        // Act
        var resolution = await ResolveAsync(Part("account-1"), ("  ghost  ", AccountMemberRole.Member), ("jane", AccountMemberRole.Member));

        // Assert
        var problem = Assert.Single(resolution.Problems);
        Assert.Equal("ghost", problem.User);
        Assert.Equal(AccountMemberProblemKind.UnknownUser, problem.Kind);
        Assert.Equal("jane-id", Assert.Single(resolution.Members).UserId);
    }

    /// <summary>
    /// A user who is a member of another account is refused, with that account's name.
    /// </summary>
    [Fact]
    public async Task ResolveAsync_ForAUserOfAnotherAccount_ReportsThatAccountByName()
    {
        // Arrange
        _members.Setup(service => service.FindOtherAccountIdAsync("kim-id", "account-1", It.IsAny<CancellationToken>())).ReturnsAsync("account-2");
        _contentManager.Setup(manager => manager.GetAsync("account-2", It.IsAny<VersionOptions>()))
            .ReturnsAsync(new ContentItem { ContentItemId = "account-2", DisplayText = "Globex" });

        // Act
        var resolution = await ResolveAsync(Part("account-1"), ("kim", AccountMemberRole.Member));

        // Assert
        var problem = Assert.Single(resolution.Problems);
        Assert.Equal(AccountMemberProblemKind.OtherAccount, problem.Kind);
        Assert.Equal("kim", problem.User);
        Assert.Equal("Globex", problem.OtherAccountName);
        Assert.Empty(resolution.Members);
    }

    /// <summary>
    /// When the other account can't be read, it is named by its id.
    /// </summary>
    [Fact]
    public async Task ResolveAsync_WhenTheOtherAccountIsGone_NamesItByItsId()
    {
        // Arrange
        _members.Setup(service => service.FindOtherAccountIdAsync("kim-id", "account-1", It.IsAny<CancellationToken>())).ReturnsAsync("account-2");

        // Act
        var resolution = await ResolveAsync(Part("account-1"), ("kim", AccountMemberRole.Member));

        // Assert
        Assert.Equal("account-2", Assert.Single(resolution.Problems).OtherAccountName);
    }

    /// <summary>
    /// A user listed twice is a member once, with the first row's role, and blank rows are skipped.
    /// </summary>
    [Fact]
    public async Task ResolveAsync_ForAUserListedTwice_AddsThemOnce_AndSkipsBlankRows()
    {
        // Act
        var resolution = await ResolveAsync(
            Part("account-1"),
            ("jane", AccountMemberRole.Admin),
            (null, AccountMemberRole.Member),
            ("   ", AccountMemberRole.Member),
            ("jane@example.com", AccountMemberRole.Member));

        // Assert
        Assert.Empty(resolution.Problems);
        var member = Assert.Single(resolution.Members);
        Assert.Equal("jane-id", member.UserId);
        Assert.Equal(AccountMemberRole.Admin, member.Role);
    }

    /// <summary>
    /// A member already on the account keeps the contact it was linked to.
    /// </summary>
    [Fact]
    public async Task ResolveAsync_ForAnExistingMember_KeepsItsContact()
    {
        // Arrange
        var part = Part("account-1", new AccountMember { UserId = "jane-id", ContactContentItemId = "contact-1" });

        // Act
        var resolution = await ResolveAsync(part, ("jane", AccountMemberRole.Member), ("bob", AccountMemberRole.Member));

        // Assert
        Assert.Equal("contact-1", resolution.Members.Single(member => member.UserId == "jane-id").ContactContentItemId);
        Assert.Null(resolution.Members.Single(member => member.UserId == "bob-id").ContactContentItemId);
    }

    /// <summary>
    /// The account itself is left out when looking for the user's other account.
    /// </summary>
    [Fact]
    public async Task ResolveAsync_LooksForAnotherAccountThanThisOne()
    {
        // Act
        await ResolveAsync(Part("account-1"), ("jane", AccountMemberRole.Member));

        // Assert
        _members.Verify(service => service.FindOtherAccountIdAsync("jane-id", "account-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    private Task<AccountMemberResolution> ResolveAsync(AccountMembersPart part, params (string User, AccountMemberRole Role)[] rows)
        => AccountMemberRules.ResolveAsync(_users.Object, _members.Object, _contentManager.Object, part, rows);

    private static AccountMembersPart Part(string accountId, params AccountMember[] members)
    {
        var item = new ContentItem { ContentItemId = accountId };
        item.Alter<AccountMembersPart>(part => part.Members = [.. members]);

        return item.GetOrCreate<AccountMembersPart>();
    }

    private void AddUser(User user)
    {
        _users.Setup(manager => manager.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        _users.Setup(manager => manager.FindByNameAsync(user.UserName)).ReturnsAsync(user);
        _users.Setup(manager => manager.GetUserIdAsync(user)).ReturnsAsync(user.UserId);
        _users.Setup(manager => manager.GetUserNameAsync(user)).ReturnsAsync(user.UserName);
        _users.Setup(manager => manager.GetEmailAsync(user)).ReturnsAsync(user.Email);
    }
}
