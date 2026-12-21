using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// A transaction is paid with the saved payment methods of its payer first (the account an invoice is billed to), then
/// of the parties that pay for the payer, then of the user who owns it, as before payers were recorded. A guest owner
/// keeps none.
/// </summary>
public sealed class TransactionPaymentMethodOwnersTests
{
    private static readonly PartyRef _account = new(PartyKinds.Account, "account-1");
    private static readonly PartyRef _user = new(PartyKinds.User, "user-1");

    [Fact]
    public async Task GetAsync_AnAccountPayerWithAUserOwner_TriesTheAccountThenTheUser()
    {
        // Arrange
        var transaction = new Transaction { OwnerId = "user-1", OwnerKind = CustomerOwnerKind.Authenticated };
        transaction.SetPayer(_account);

        // Act
        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, new ServiceCollection().BuildServiceProvider(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([_account, _user], owners);
    }

    [Fact]
    public async Task GetAsync_AnAccountPayerWithAGuestOwner_TriesOnlyTheAccount()
    {
        // Arrange: an invoice billed to an account is owned by the invoice itself, reached by its pay link.
        var transaction = new Transaction { OwnerId = "invoice-1", OwnerKind = CustomerOwnerKind.Guest };
        transaction.SetPayer(_account);

        // Act
        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, new ServiceCollection().BuildServiceProvider(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([_account], owners);
    }

    [Fact]
    public async Task GetAsync_ATransactionWithoutAPayer_TriesItsUserOwner_AsBefore()
    {
        // Arrange
        var transaction = new Transaction { OwnerId = "user-1", OwnerKind = CustomerOwnerKind.Authenticated };

        // Act
        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, new ServiceCollection().BuildServiceProvider(), TestContext.Current.CancellationToken);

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

        var services = new ServiceCollection().AddSingleton(resolver.Object).BuildServiceProvider();

        // Act
        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, services, TestContext.Current.CancellationToken);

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
}
