using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// A transaction is paid with the saved payment methods of its payer first (the account an invoice is billed to), then
/// of the parties that pay for the payer. The user who owns it pays with theirs only when they owe it themselves.
/// </summary>
public sealed class TransactionPaymentMethodOwnersTests
{
    private static readonly PartyRef _account = new(PartyKinds.Account, "account-1");
    private static readonly PartyRef _user = new(PartyKinds.User, "user-1");

    [Fact]
    public async Task GetAsync_AnAccountPayerWithAUserOwner_NeverTriesTheUser()
    {
        // Arrange: a buyer placed it for their account, which owes it.
        var transaction = new Transaction { OwnerId = "user-1", OwnerKind = CustomerOwnerKind.Authenticated };
        transaction.SetPayer(_account);

        // Act
        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, resolver: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([_account], owners);
    }

    [Theory]
    [InlineData("User")]
    [InlineData("user")]
    public async Task GetAsync_AUserPayer_TriesTheUser_WhateverTheCaseOfTheKind(string kind)
    {
        // Arrange
        var transaction = new Transaction { OwnerId = "user-1", OwnerKind = CustomerOwnerKind.Authenticated };
        transaction.SetPayer(new PartyRef(kind, "user-1"));

        // Act
        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, resolver: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([_user], owners);
    }

    [Fact]
    public async Task GetAsync_AnotherUsersDebt_NeverTriesTheUserWhoPlacedIt()
    {
        // Arrange
        var payer = new PartyRef(PartyKinds.User, "user-2");
        var transaction = new Transaction { OwnerId = "user-1", OwnerKind = CustomerOwnerKind.Authenticated };
        transaction.SetPayer(payer);

        // Act
        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, resolver: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([payer], owners);
    }

    [Fact]
    public async Task GetAsync_AnAccountPayerWithAGuestOwner_TriesOnlyTheAccount()
    {
        // Arrange: an invoice billed to an account is owned by the invoice itself, reached by its pay link.
        var transaction = new Transaction { OwnerId = "invoice-1", OwnerKind = CustomerOwnerKind.Guest };
        transaction.SetPayer(_account);

        // Act
        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, resolver: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([_account], owners);
    }

    [Fact]
    public async Task GetAsync_ATransactionWithoutAPayer_TriesItsUserOwner_AsBefore()
    {
        // Arrange
        var transaction = new Transaction { OwnerId = "user-1", OwnerKind = CustomerOwnerKind.Authenticated };

        // Act
        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, resolver: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([_user], owners);
    }

    [Fact]
    public async Task GetAsync_AddsThePartiesTheResolverNames_AfterThePayer()
    {
        // Arrange: a customer record pays with the cards its user keeps.
        var customer = new PartyRef(PartyKinds.Customer, "customer-1");
        var transaction = new Transaction { OwnerId = "invoice-1", OwnerKind = CustomerOwnerKind.Guest };
        transaction.SetPayer(customer);

        var resolver = new Mock<IPaymentMethodOwnerResolver>();
        resolver.Setup(value => value.GetOwnersAsync(customer, It.IsAny<CancellationToken>())).ReturnsAsync([customer, _user]);

        // Act
        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, resolver.Object, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([customer, _user], owners);
    }

    [Fact]
    public async Task GetDefaultAsync_ReturnsTheFirstPartysDefault_InOrder()
    {
        // Arrange
        var userCard = new CustomerPaymentMethod { ItemId = "user-card", Owner = _user };
        var store = new Mock<ISavedPaymentMethodStore>();
        store.Setup(value => value.GetDefaultAsync(_user, It.IsAny<CancellationToken>())).ReturnsAsync(userCard);

        // Act
        var chosen = await TransactionPaymentMethodOwners.GetDefaultAsync(store.Object, [_account, _user], TestContext.Current.CancellationToken);

        // Assert: the account keeps none, so the user's is charged.
        Assert.Same(userCard, chosen);
    }

    [Fact]
    public void IsOwnedByAny_RefusesAPaymentMethodOfAnotherParty()
    {
        // Arrange
        var theirs = new CustomerPaymentMethod { ItemId = "theirs", Owner = new PartyRef(PartyKinds.Account, "account-2") };
        var legacy = new CustomerPaymentMethod { ItemId = "legacy", OwnerId = "user-1" };

        // Act and assert: a method kept before owners had a kind is its user's.
        Assert.False(TransactionPaymentMethodOwners.IsOwnedByAny(theirs, [_account, _user]));
        Assert.True(TransactionPaymentMethodOwners.IsOwnedByAny(legacy, [_account, _user]));
    }

    [Theory]
    [InlineData("the buyer", false)]
    [InlineData("the buyer, with their own card", true)]
    [InlineData("the buyer, who manages the account's billing", true)]
    [InlineData("a billing admin", true)]
    [InlineData("an owner who owes it", true)]
    public async Task MayBeNamedToAsync_NamesAnAccountsPaymentMethodOnlyToWhoManagesItsBilling(string who, bool expected)
    {
        // Arrange
        var transaction = new Transaction { OwnerId = "user-1", OwnerKind = CustomerOwnerKind.Authenticated };

        if (who != "an owner who owes it")
        {
            transaction.SetPayer(_account);
        }

        var method = new CustomerPaymentMethod { ItemId = "card", Owner = who == "the buyer, with their own card" ? _user : _account };
        var membership = Membership(who == "the buyer, who manages the account's billing" ? ["user-1", "admin-1"] : ["admin-1"]);
        var person = CustomerOwner.ForUser(who == "a billing admin" ? "admin-1" : "user-1");

        // Act
        var named = await TransactionPaymentMethodOwners.MayBeNamedToAsync(transaction, method, person, membership, resolver: null, keptAtCheckout: false, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, named);
    }

    [Theory]
    [InlineData("the buyer's, kept at their checkout", "user-1", true)]
    [InlineData("the buyer's, kept at their checkout", "admin-1", false)]
    [InlineData("the buyer's", "admin-1", false)]
    [InlineData("a party's that pays for the account", "admin-1", true)]
    [InlineData("a party's that pays for the account", "user-1", false)]
    [InlineData("unknown", "admin-1", false)]
    public async Task MayBeNamedToAsync_NamesABillingManagerOnlyWhatThePayerOrAPartyPayingForItOwns(string whose, string userId, bool expected)
    {
        // Arrange: user-1 ordered for the account, whose billing admin-1 manages.
        var parent = new PartyRef(PartyKinds.Account, "parent-1");
        var transaction = new Transaction { OwnerId = "user-1", OwnerKind = CustomerOwnerKind.Authenticated };
        transaction.SetPayer(_account);

        var resolver = new Mock<IPaymentMethodOwnerResolver>();
        resolver
            .Setup(value => value.GetOwnersAsync(It.IsAny<PartyRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([_account, parent]);

        var method = whose switch
        {
            "the buyer's" => new CustomerPaymentMethod { ItemId = "card", Owner = _user },
            "a party's that pays for the account" => new CustomerPaymentMethod { ItemId = "card", Owner = parent },
            _ => null,
        };

        // Act
        var named = await TransactionPaymentMethodOwners.MayBeNamedToAsync(
            transaction,
            method,
            CustomerOwner.ForUser(userId),
            Membership(["admin-1"]),
            resolver.Object,
            keptAtCheckout: whose == "the buyer's, kept at their checkout",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, named);
    }

    [Fact]
    public async Task BillingContacts_AreThePayersBillingMembers_ThenItsBillingEmail_AndNoneForAnOwnerWhoAnswersForIt()
    {
        // Arrange
        var ordered = new Transaction { OwnerId = "user-1", OwnerKind = CustomerOwnerKind.Authenticated };
        ordered.SetPayer(_account);

        var own = new Transaction { OwnerId = "user-1", OwnerKind = CustomerOwnerKind.Authenticated };

        // The debt of an invoice billed to the account: its owner is the invoice, reached at the bill-to contact.
        var invoice = new Transaction { OwnerId = "invoice-1", OwnerKind = CustomerOwnerKind.Guest, GuestContactEmail = "ap@acme.example", PayerContact = new ContactInfo { Email = "ap@acme.example" } };
        invoice.SetPayer(_account);

        var profiles = new Mock<IPartyBillingProfileService>();
        profiles.Setup(service => service.GetAsync(_account, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PartyBillingProfile { Party = _account, Contact = new ContactInfo { Name = "Acme", Email = "billing@acme.example" } });

        // Act
        var members = await TransactionBillingContacts.GetAsync(ordered, Membership(["admin-1", "admin-2"]), profiles.Object, TestContext.Current.CancellationToken);
        var email = await TransactionBillingContacts.GetAsync(ordered, Membership([]), profiles.Object, TestContext.Current.CancellationToken);
        var nobody = await TransactionBillingContacts.GetAsync(ordered, Membership([]), billingProfiles: null, TestContext.Current.CancellationToken);
        var forOwn = await TransactionBillingContacts.GetAsync(own, Membership(["admin-1"]), profiles.Object, TestContext.Current.CancellationToken);
        var forInvoice = await TransactionBillingContacts.GetAsync(invoice, Membership(["admin-1"]), profiles.Object, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([CustomerOwner.ForUser("admin-1"), CustomerOwner.ForUser("admin-2")], members.Select(contact => contact.Owner));
        Assert.Equal("billing@acme.example", Assert.Single(email).Contact.Email);
        Assert.Empty(nobody);
        Assert.Empty(forOwn);
        Assert.Empty(forInvoice);
    }

    private static PartyMembershipService Membership(string[] billingUserIds)
    {
        var source = new Mock<IPartyMemberSource>();
        source.SetupGet(value => value.Kind).Returns(PartyKinds.Account);
        source.Setup(value => value.GetMemberUserIdsAsync(_account, PartyAccess.Billing, It.IsAny<CancellationToken>())).ReturnsAsync(billingUserIds);

        return new PartyMembershipService([source.Object]);
    }
}
