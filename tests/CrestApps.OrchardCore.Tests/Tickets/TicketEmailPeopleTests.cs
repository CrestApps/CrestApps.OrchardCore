using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Agent.Users;
using CrestApps.OrchardCore.Tickets.Email.Services;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Who the address of an e-mail is among the site's users, read through ASP.NET Core Identity's user manager.
/// </summary>
public sealed class TicketEmailPeopleTests
{
    [Fact]
    public async Task FindUserAsync_SaysWhetherTheAddressIsConfirmed()
    {
        // Arrange
        var people = People(
            new User { UserId = "user-ann", Email = "ann@example.com", EmailConfirmed = true, IsEnabled = true },
            new User { UserId = "user-bob", Email = "bob@example.com", EmailConfirmed = false, IsEnabled = true });

        // Act
        var ann = await people.FindUserAsync("ann@example.com");
        var bob = await people.FindUserAsync("bob@example.com");
        var nobody = await people.FindUserAsync("nobody@example.com");

        // Assert
        Assert.Equal("user-ann", ann.UserId);
        Assert.True(ann.IsConfirmed);
        Assert.Equal("user-bob", bob.UserId);
        Assert.False(bob.IsConfirmed);
        Assert.Null(nobody);
    }

    [Fact]
    public async Task FindAccountPersonAsync_AMemberWhoNeverConfirmedTheAddress_IsNobodyOfTheAccount()
    {
        // Arrange: both users are members of the account.
        var people = People(
            new User { UserId = "user-ann", Email = "ann@example.com", EmailConfirmed = true, IsEnabled = true },
            new User { UserId = "user-bob", Email = "bob@example.com", EmailConfirmed = false, IsEnabled = true });

        // Act
        var ann = await people.FindAccountPersonAsync("account-acme", "ann@example.com", TestContext.Current.CancellationToken);
        var bob = await people.FindAccountPersonAsync("account-acme", "bob@example.com", TestContext.Current.CancellationToken);

        // Assert: they are a member all the same, which is what the agents are told.
        Assert.Equal(new PartyRef(PartyKinds.User, "user-ann"), ann);
        Assert.Null(bob);
        Assert.True(await people.IsAccountMemberAsync("account-acme", "user-bob", TestContext.Current.CancellationToken));
        Assert.False(await people.IsAccountMemberAsync("account-other", "user-bob", TestContext.Current.CancellationToken));
        Assert.False(await people.IsAccountMemberAsync(null, "user-bob", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task FindUserAsync_ADisabledOrLockedOutUser_CannotSignIn()
    {
        // Arrange
        var people = People(
            new User { UserId = "user-ann", Email = "ann@example.com", EmailConfirmed = true, IsEnabled = true },
            new User { UserId = "user-off", Email = "off@example.com", EmailConfirmed = true, IsEnabled = false },
            new User { UserId = "user-out", Email = "out@example.com", EmailConfirmed = true, IsEnabled = true, IsLockoutEnabled = true, LockoutEndUtc = DateTime.UtcNow.AddMinutes(5) });

        // Act and assert
        Assert.True((await people.FindUserAsync("ann@example.com")).CanSignIn);
        Assert.False((await people.FindUserAsync("off@example.com")).CanSignIn);
        Assert.False((await people.FindUserAsync("out@example.com")).CanSignIn);
    }

    private static TicketEmailPeople People(params User[] users)
    {
        var store = new FakeUserStore();
        store.Users.AddRange(users);

        var manager = new UserManager<IUser>(
            store,
            Options.Create(new IdentityOptions()),
            new PasswordHasher<IUser>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<IUser>>.Instance);

        var membership = new Mock<IPartyMembershipService>();
        membership.Setup(service => service.IsMemberAsync(new PartyRef(PartyKinds.Account, "account-acme"), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        return new TicketEmailPeople(Mock.Of<IContentManager>(), Mock.Of<ITicketAccessService>(), new UserPrincipals(Mock.Of<ISiteService>(), manager), users: manager, memberships: membership.Object);

    }
}
