using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Parties;
using Moq;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// A person manages their own payment methods and those of the accounts they are an admin of, with the permission; every
/// other party is not found, and the reference found is the one payment methods are kept under.
/// </summary>
public sealed class PartyPaymentMethodsAccessTests
{
    private const string AccountId = "account-1";

    private static readonly PartyRef _account = new(PartyKinds.Account, AccountId);

    [Theory]
    [InlineData("admin", "Account", AccountId, true)]
    [InlineData("admin", "account", AccountId, true)]
    [InlineData("buyer", "Account", AccountId, false)]
    [InlineData("stranger", "Account", AccountId, false)]
    [InlineData("admin", "Account", "account-2", false)]
    [InlineData("admin", "Customer", AccountId, false)]
    [InlineData("admin", "Account", "", false)]
    [InlineData("admin", "", AccountId, false)]
    public async Task FindAsync_FindsAnAccount_ForItsAdminOnly(string userId, string kind, string id, bool found)
    {
        var party = await Access().FindAsync(User(userId), kind, id, TestContext.Current.CancellationToken);

        Assert.Equal(found ? _account : default, party);
    }

    [Theory]
    [InlineData("buyer", "User", "buyer", true)]
    [InlineData("buyer", "user", "buyer", true)]
    [InlineData("buyer", "User", "admin", false)]
    public async Task FindAsync_FindsAUser_ForThemselvesOnly(string userId, string kind, string id, bool found)
    {
        var party = await Access().FindAsync(User(userId), kind, id, TestContext.Current.CancellationToken);

        Assert.Equal(found ? new PartyRef(PartyKinds.User, userId) : default, party);
    }

    [Fact]
    public async Task WithoutThePermission_AnAdminFindsAndListsNothing()
    {
        // Arrange
        var access = Access(authorized: false);

        // Act and assert
        Assert.True((await access.FindAsync(User("admin"), PartyKinds.Account, AccountId, TestContext.Current.CancellationToken)).IsEmpty);
        Assert.True((await access.FindAsync(User("admin"), PartyKinds.User, "admin", TestContext.Current.CancellationToken)).IsEmpty);
        Assert.Empty(await access.ListAsync(User("admin"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SomeoneNotSignedIn_FindsAndListsNothing()
    {
        // Arrange: an identity without an authentication type is not signed in, whatever it claims.
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "admin")]));

        // Act and assert
        Assert.True((await Access().FindAsync(anonymous, PartyKinds.Account, AccountId, TestContext.Current.CancellationToken)).IsEmpty);
        Assert.Empty(await Access().ListAsync(anonymous, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ListAsync_ListsTheAccountsOfAnAdmin_AndNoneOfAPlainMember()
    {
        Assert.Equal([_account], (await Access().ListAsync(User("admin"), TestContext.Current.CancellationToken)).Select(entry => entry.Party));
        Assert.Empty(await Access().ListAsync(User("buyer"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task APartyThatPaysWithAnothersPaymentMethods_HasNoPageOfItsOwn()
    {
        // Arrange: a payment method added to it would be charged ahead of the ones its user knows about.
        var profiles = new Mock<IPartyBillingProfileService>();
        profiles
            .Setup(service => service.GetAsync(_account, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PartyBillingProfile { PaymentMethodOwner = new PartyRef(PartyKinds.User, "admin") });

        var access = Access(profiles: profiles.Object);

        // Act and assert
        Assert.Empty(await access.ListAsync(User("admin"), TestContext.Current.CancellationToken));
        Assert.True((await access.FindAsync(User("admin"), PartyKinds.Account, AccountId, TestContext.Current.CancellationToken)).IsEmpty);
    }

    private static PartyPaymentMethodsAccess Access(bool authorized = true, IPartyBillingProfileService profiles = null)
        => new(
            new FakeAuthorizationService((permission, _) => authorized && permission.Name == CheckoutPermissions.ManageOwnPaymentMethods.Name),
            AccountMembershipFixture.CreateMembership(AccountId, ("admin", AccountMemberRole.Admin), ("buyer", AccountMemberRole.Member)),
            profiles);

    private static ClaimsPrincipal User(string id)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "test"));
}
