using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Drivers;
using CrestApps.OrchardCore.Accounts.Handlers;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Accounts.ViewModels;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Security;
using OrchardCore.Users.Handlers;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Accounts;

/// <summary>
/// A user's account is chosen on the user editor's Account Membership card. The card checks the choice when the form is
/// posted and the change is made once the user is saved, in the account's members part, so everything that reads an
/// account's members sees it: setting an account adds the user as a member, choosing another moves them, choosing none
/// takes them out, and a change of role is kept.
/// </summary>
public sealed class UserAccountMembershipTests
{
    private readonly Dictionary<string, ContentItem> _accounts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _readOnlyAccounts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _grants = [AccountsPermissions.ManageAccountMembers.Name, CommonPermissions.EditContent.Name];
    private readonly List<string> _saved = [];
    private readonly Mock<IContentManager> _contentManager = new();
    private readonly Mock<IAccountMemberService> _members = new();

    public UserAccountMembershipTests()
    {
        AddAccount("acme", "Acme");
        AddAccount("globex", "Globex");

        _contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions _) => id is not null && _accounts.TryGetValue(id, out var account) ? account : null);
        _contentManager.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>()))
            .Callback((ContentItem item) => _saved.Add(item.ContentItemId))
            .Returns(Task.CompletedTask);

        // The member index, read from the accounts as they are now.
        _members.Setup(service => service.FindOtherAccountIdAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, string exceptId, CancellationToken _) => _accounts.Values
                .Where(account => Members(account).Any(member => member.UserId == userId))
                .Select(account => account.ContentItemId)
                .FirstOrDefault(id => !string.Equals(id, exceptId, StringComparison.Ordinal)));
        _members.Setup(service => service.FindAccountAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => _accounts.Values.FirstOrDefault(account => Members(account).Any(member => member.UserId == userId)));
    }

    /// <summary>
    /// Saving a user with an account chosen makes them a member of it, with their user name, email and role.
    /// </summary>
    [Fact]
    public async Task ChoosingAnAccount_AddsTheUserAsAMember_WhenTheUserIsSaved()
    {
        // Arrange
        var (driver, service) = Create();
        var user = User("jane");

        // Act
        var errors = await PostAsync(driver, user, "acme", AccountMemberRole.Admin);

        // Assert: nothing changes until the user is saved.
        Assert.Equal(0, errors);
        Assert.Empty(Members(_accounts["acme"]));

        await SaveUserAsync(service, user);

        var member = Assert.Single(Members(_accounts["acme"]));
        Assert.Equal("jane-id", member.UserId);
        Assert.Equal("jane", member.UserName);
        Assert.Equal("jane@example.com", member.Email);
        Assert.Equal(AccountMemberRole.Admin, member.Role);
    }

    /// <summary>
    /// A new user gets their id only when created, so the account chosen on the create page is applied then.
    /// </summary>
    [Fact]
    public async Task ChoosingAnAccount_ForANewUser_AddsThemOnceCreated()
    {
        // Arrange
        var (driver, service) = Create();
        var user = new User { UserName = "new", Email = "new@example.com" };

        // Act
        var errors = await PostAsync(driver, user, "acme", AccountMemberRole.Member, isNew: true);
        user.UserId = "new-id";
        await new UserAccountMembershipEventHandler(Provider(service)).CreatedAsync(new UserCreateContext(user));

        // Assert
        Assert.Equal(0, errors);
        Assert.Equal("new-id", Assert.Single(Members(_accounts["acme"])).UserId);
    }

    /// <summary>
    /// Choosing another account moves the user: they leave the account they were in and join the new one.
    /// </summary>
    [Fact]
    public async Task ChoosingAnotherAccount_MovesTheUser()
    {
        // Arrange
        AddMember("acme", "jane-id", AccountMemberRole.Admin, contactId: "contact-1");
        var (driver, service) = Create();
        var user = User("jane");

        // Act
        var errors = await PostAsync(driver, user, "globex", AccountMemberRole.Member);
        await SaveUserAsync(service, user);

        // Assert
        Assert.Equal(0, errors);
        Assert.Empty(Members(_accounts["acme"]));
        var member = Assert.Single(Members(_accounts["globex"]));
        Assert.Equal("jane-id", member.UserId);
        Assert.Equal(AccountMemberRole.Member, member.Role);
        Assert.Null(member.ContactContentItemId);
    }

    /// <summary>
    /// Choosing no account takes the user out of theirs; the account's other members stay.
    /// </summary>
    [Fact]
    public async Task ChoosingNoAccount_TakesTheUserOut()
    {
        // Arrange
        AddMember("acme", "jane-id", AccountMemberRole.Member);
        AddMember("acme", "bob-id", AccountMemberRole.Admin);
        var (driver, service) = Create();
        var user = User("jane");

        // Act
        var errors = await PostAsync(driver, user, null, AccountMemberRole.Member);
        await SaveUserAsync(service, user);

        // Assert
        Assert.Equal(0, errors);
        Assert.Equal("bob-id", Assert.Single(Members(_accounts["acme"])).UserId);
    }

    /// <summary>
    /// Keeping the account and changing the role changes the role only, and the member keeps its contact.
    /// </summary>
    [Fact]
    public async Task ChangingTheRole_KeepsTheMemberAndItsContact()
    {
        // Arrange
        AddMember("acme", "jane-id", AccountMemberRole.Member, contactId: "contact-1");
        var (driver, service) = Create();
        var user = User("jane");

        // Act
        await PostAsync(driver, user, "acme", AccountMemberRole.Admin);
        await SaveUserAsync(service, user);

        // Assert
        var member = Assert.Single(Members(_accounts["acme"]));
        Assert.Equal(AccountMemberRole.Admin, member.Role);
        Assert.Equal("contact-1", member.ContactContentItemId);
    }

    /// <summary>
    /// Saving the user with the same account and role changes nothing, so the account is not saved again.
    /// </summary>
    [Fact]
    public async Task KeepingTheSameAccountAndRole_SavesNothing()
    {
        // Arrange
        AddMember("acme", "jane-id", AccountMemberRole.Member);
        var (driver, service) = Create();
        var user = User("jane");

        // Act
        await PostAsync(driver, user, "acme", AccountMemberRole.Member);
        await SaveUserAsync(service, user);

        // Assert
        Assert.Empty(_saved);
        Assert.Single(Members(_accounts["acme"]));
    }

    /// <summary>
    /// An account that no longer exists is refused on the card, and nothing changes when the user is saved.
    /// </summary>
    [Fact]
    public async Task AnAccountThatIsGone_IsRefused()
    {
        // Arrange
        AddMember("acme", "jane-id", AccountMemberRole.Member);
        var (driver, service) = Create();
        var user = User("jane");

        // Act
        var (errors, messages) = await PostWithMessagesAsync(driver, user, "deleted", AccountMemberRole.Member);
        await SaveUserAsync(service, user);

        // Assert
        Assert.Equal(1, errors);
        Assert.Contains("The selected account no longer exists.", messages);
        Assert.Single(Members(_accounts["acme"]));
    }

    /// <summary>
    /// An account the editor may not edit is refused, as is moving a user out of such an account.
    /// </summary>
    [Fact]
    public async Task AnAccountTheEditorCannotEdit_IsRefused_BothWays()
    {
        // Arrange
        AddMember("acme", "jane-id", AccountMemberRole.Member);
        _readOnlyAccounts.Add("globex");
        var (driver, _) = Create();

        // Act
        var (intoErrors, intoMessages) = await PostWithMessagesAsync(driver, User("jane"), "globex", AccountMemberRole.Member);

        _readOnlyAccounts.Clear();
        _readOnlyAccounts.Add("acme");
        var (outErrors, outMessages) = await PostWithMessagesAsync(driver, User("jane"), null, AccountMemberRole.Member);

        // Assert
        Assert.Equal(1, intoErrors);
        Assert.Contains("You can't change the members of Globex.", intoMessages);
        Assert.Equal(1, outErrors);
        Assert.Contains("This user belongs to Acme, whose members you can't change.", outMessages);
    }

    /// <summary>
    /// A user without the permission to manage account members neither sees the card nor changes anything with it.
    /// </summary>
    [Fact]
    public async Task WithoutManageAccountMembers_TheCardIsNotShown_AndChangesNothing()
    {
        // Arrange
        _grants.Remove(AccountsPermissions.ManageAccountMembers.Name);
        var (driver, service) = Create();
        var user = User("jane");

        // Act
        var editor = await driver.EditAsync(user, new BuildEditorContext(null, string.Empty, false, string.Empty, null, null, new FakeUpdateModel(null)));
        var update = await driver.UpdateAsync(user, Context(new UserAccountMembershipViewModel { AccountContentItemId = "acme", Rendered = true }, isNew: false));
        await SaveUserAsync(service, user);

        // Assert
        Assert.Null(editor);
        Assert.Null(update);
        Assert.Empty(Members(_accounts["acme"]));
    }

    /// <summary>
    /// A form without the card, such as one posted by a script, does not read as "no account".
    /// </summary>
    [Fact]
    public async Task AFormWithoutTheCard_KeepsTheMembership()
    {
        // Arrange
        AddMember("acme", "jane-id", AccountMemberRole.Member);
        var (driver, service) = Create();
        var user = User("jane");

        // Act
        await driver.UpdateAsync(user, Context(new UserAccountMembershipViewModel { Rendered = false }, isNew: false));
        await SaveUserAsync(service, user);

        // Assert
        Assert.Single(Members(_accounts["acme"]));
    }

    /// <summary>
    /// A user listed in two accounts, which only data saved before the rule can have, is taken out of both when moved.
    /// </summary>
    [Fact]
    public async Task SetAsync_TakesTheUserOutOfEveryOtherAccount()
    {
        // Arrange
        AddAccount("initech", "Initech");
        AddMember("acme", "jane-id", AccountMemberRole.Member);
        AddMember("globex", "jane-id", AccountMemberRole.Member);
        var (_, service) = Create();

        // Act
        var done = await service.SetAsync("jane-id", "jane", "jane@example.com", "initech", AccountMemberRole.Member);

        // Assert
        Assert.True(done);
        Assert.Empty(Members(_accounts["acme"]));
        Assert.Empty(Members(_accounts["globex"]));
        Assert.Single(Members(_accounts["initech"]));
    }

    private (UserAccountMembershipDisplayDriver Driver, UserAccountMembershipService Service) Create()
    {
        var service = new UserAccountMembershipService(_members.Object, _contentManager.Object);
        var authorization = new Mock<IAuthorizationService>();

        authorization
            .Setup(auth => auth.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object resource, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().All(requirement => _grants.Contains(requirement.Permission.Name)) &&
                !(resource is ContentItem item && _readOnlyAccounts.Contains(item.ContentItemId))
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        var httpContextAccessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "admin")], "Test")) },
        };

        return (new UserAccountMembershipDisplayDriver(service, authorization.Object, httpContextAccessor, new Localizer()), service);
    }

    private static async Task<int> PostAsync(UserAccountMembershipDisplayDriver driver, User user, string accountId, AccountMemberRole role, bool isNew = false)
        => (await PostWithMessagesAsync(driver, user, accountId, role, isNew)).Errors;

    private static async Task<(int Errors, List<string> Messages)> PostWithMessagesAsync(UserAccountMembershipDisplayDriver driver, User user, string accountId, AccountMemberRole role, bool isNew = false)
    {
        var context = Context(new UserAccountMembershipViewModel { AccountContentItemId = accountId, Role = role, Rendered = true }, isNew);

        await driver.UpdateAsync(user, context);

        var modelState = context.Updater.ModelState;

        return (modelState.ErrorCount, [.. modelState.Values.SelectMany(entry => entry.Errors).Select(error => error.ErrorMessage)]);
    }

    private static UpdateEditorContext Context(UserAccountMembershipViewModel posted, bool isNew)
        => new(null, string.Empty, isNew, string.Empty, null, null, new FakeUpdateModel(posted));

    private static Task SaveUserAsync(UserAccountMembershipService service, User user)
        => new UserAccountMembershipEventHandler(Provider(service)).UpdatedAsync(new UserUpdateContext(user));

    private static ServiceProvider Provider(UserAccountMembershipService service)
        => new ServiceCollection().AddSingleton(service).BuildServiceProvider();

    private static User User(string name)
        => new() { UserId = $"{name}-id", UserName = name, Email = $"{name}@example.com" };

    private void AddAccount(string id, string name)
    {
        var account = new ContentItem { ContentItemId = id, ContentItemVersionId = id + "-v1", ContentType = "Account", DisplayText = name, Published = true, Latest = true };

        account.Alter<AccountMembersPart>(part => part.Members = []);
        _accounts[id] = account;
    }

    private void AddMember(string accountId, string userId, AccountMemberRole role, string contactId = null)
        => _accounts[accountId].Alter<AccountMembersPart>(part => part.Members.Add(new AccountMember
        {
            UserId = userId,
            UserName = userId.Replace("-id", string.Empty, StringComparison.Ordinal),
            Email = userId.Replace("-id", "@example.com", StringComparison.Ordinal),
            Role = role,
            ContactContentItemId = contactId,
        }));

    private static List<AccountMember> Members(ContentItem account)
        => account.TryGet<AccountMembersPart>(out var part) ? part.Members ?? [] : [];

    private sealed class Localizer : IStringLocalizer<UserAccountMembershipDisplayDriver>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
