using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// The parties whose saved payment methods pay what a party owes: the party itself, then the party its billing profile
/// names as the owner of its payment methods.
/// </summary>
public sealed class DefaultPaymentMethodOwnerResolverTests
{
    private static readonly PartyRef _customer = new(PartyKinds.Customer, "customer-1");
    private static readonly PartyRef _user = new(PartyKinds.User, "user-1");

    [Fact]
    public async Task GetOwnersAsync_APartyWhoseProfileNamesAnOwner_ReturnsThePartyThenTheOwner()
    {
        // Arrange
        var profiles = new Mock<IPartyBillingProfileService>();
        profiles.Setup(service => service.GetAsync(_customer, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PartyBillingProfile { Party = _customer, PaymentMethodOwner = _user });

        var resolver = new DefaultPaymentMethodOwnerResolver(profiles.Object);

        // Act
        var owners = await resolver.GetOwnersAsync(_customer, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([_customer, _user], owners);
    }

    [Fact]
    public async Task GetOwnersAsync_WithoutBillingProfiles_ReturnsThePartyAlone()
    {
        // Arrange
        var account = new PartyRef(PartyKinds.Account, "account-1");
        var resolver = new DefaultPaymentMethodOwnerResolver();

        // Act
        var owners = await resolver.GetOwnersAsync(account, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([account], owners);
    }

    [Fact]
    public async Task GetOwnersAsync_AKindTypedInAnotherCase_IsReturnedAsItsSourceRegisteredIt()
    {
        // Arrange: some databases compare text exactly, so methods kept for the Account are not found for the account.
        var typed = new PartyRef("account", "account-1");
        var profiles = new Mock<IPartyBillingProfileService>();
        profiles.Setup(service => service.GetAsync(It.IsAny<PartyRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PartyRef party, CancellationToken _) => new PartyBillingProfile { Party = party, PaymentMethodOwner = new PartyRef("user", "user-1") });

        var resolver = new DefaultPaymentMethodOwnerResolver(profiles.Object, new PartyDirectory([Source(PartyKinds.Account), Source(PartyKinds.User)]));

        // Act
        var owners = await resolver.GetOwnersAsync(typed, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([new PartyRef(PartyKinds.Account, "account-1"), _user], owners);
    }

    private static IPartySource Source(string kind)
        => Mock.Of<IPartySource>(source => source.Kind == kind);

    [Fact]
    public async Task GetOwnersAsync_AnEmptyPayer_ReturnsNone()
    {
        // Arrange
        var resolver = new DefaultPaymentMethodOwnerResolver(Mock.Of<IPartyBillingProfileService>());

        // Act
        var owners = await resolver.GetOwnersAsync(default, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(owners);
    }
}
