using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Invoicing;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// The saved card charge service is the one charge-and-retry path for every module that collects a debt with a card:
/// invoices, installment plans and booking balances. A module that owns its card and retry schedule sets them on the
/// charge (the card a checkout kept, its own retry days); the service charges that card, retries on those days, tells
/// the module about each decline, and hands the debt over when no retry is left.
/// </summary>
public sealed class SavedPaymentMethodChargeServiceTests
{
    [Fact]
    public async Task AChargeWithItsOwnCardAndRetryDays_ChargesThatCard_RetriesOnThoseDays_AndReportsEachDecline()
    {
        // Arrange: a debt whose module set the charge itself: the card its checkout kept, retried once two days later.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var transactionId = await SeedDebtAsync(harness, new TransactionAutoCharge
        {
            SourceSessionId = "deposit-session",
            RetryDays = [2],
            NextAttemptUtc = InvoicingTestHarness.Now,
        });

        harness.ChargeOutcomes.Enqueue(SavedPaymentMethodChargeStatus.Declined);
        harness.ChargeOutcomes.Enqueue(SavedPaymentMethodChargeStatus.Declined);

        // Act
        var first = await ChargeAsync(harness, transactionId);
        var afterFirst = await harness.FindTransactionAsync(transactionId);
        var second = await ChargeAsync(harness, transactionId);
        var afterSecond = await harness.FindTransactionAsync(transactionId);

        // Assert
        Assert.Equal(["kept:deposit-session", "kept:deposit-session"], harness.ChargedCards);
        Assert.Equal((false, InvoicingTestHarness.Now.AddDays(2)), (first.HandedOver, first.NextAttemptUtc));
        Assert.Equal((1, InvoicingTestHarness.Now.AddDays(2)), (afterFirst.AutoCharge.Attempts, afterFirst.AutoCharge.NextAttemptUtc));

        var declined = Assert.Single(harness.DeclinedCharges);
        Assert.Equal((transactionId, InvoicingTestHarness.Now.AddDays(2)), (declined.TransactionId, declined.NextAttemptUtc));

        Assert.True(second.HandedOver);
        Assert.Null(afterSecond.AutoCharge);
    }

    [Fact]
    public async Task AChargeWithNoRetryDays_IsHandedOverAtTheFirstDecline_WithoutADeclinedEvent()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var transactionId = await SeedDebtAsync(harness, new TransactionAutoCharge
        {
            SourceSessionId = "deposit-session",
            RetryDays = [],
            NextAttemptUtc = InvoicingTestHarness.Now,
        });

        harness.ChargeOutcomes.Enqueue(SavedPaymentMethodChargeStatus.Declined);

        // Act
        var result = await ChargeAsync(harness, transactionId);

        // Assert
        Assert.True(result.HandedOver);
        Assert.Empty(harness.DeclinedCharges);
    }

    // Staff ask for a charge that waits while the sweep makes it: the sweep takes the scheduled charge off with it.
    [Fact]
    public async Task AChargeAskedForWhileTheSweepMadeIt_ChargesNothing_AndIsNoFailure()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var transactionId = await SeedDebtAsync(harness, new TransactionAutoCharge { SourceSessionId = "deposit-session", NextAttemptUtc = InvoicingTestHarness.Now });
        await SweepAsync(harness, InvoicingTestHarness.Now.AddHours(1));

        // Act
        var result = await ChargeAsync(harness, transactionId);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Null(result.ChargeStatus);
        Assert.Equal((TransactionStatus.Paid, null), (result.Transaction.Status, result.Transaction.AutoCharge));
        Assert.Equal(["kept:deposit-session"], harness.ChargedCards);
    }

    [Fact]
    public async Task ADebtThatIsStillOwed_WithNoChargeScheduled_IsNotCharged_AndSaysWhy()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var transactionId = await SeedDebtAsync(harness, charge: null);

        // Act
        var result = await ChargeAsync(harness, transactionId);

        // Assert
        Assert.Equal("No charge of a saved payment method is scheduled on this transaction.", Assert.Single(result.Errors));
        Assert.Empty(harness.ChargedCards);
    }

    [Fact]
    public async Task AChargeSetOnTheTransaction_IsChargedByTheSweepOnItsDay()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var transactionId = await SeedDebtAsync(harness, new TransactionAutoCharge
        {
            SourceSessionId = "deposit-session",
            RetryDays = [1, 1],
            NextAttemptUtc = InvoicingTestHarness.Now.AddDays(3),
        });

        // Act
        var early = await SweepAsync(harness, InvoicingTestHarness.Now.AddDays(1));
        var onTime = await SweepAsync(harness, InvoicingTestHarness.Now.AddDays(3).AddHours(1));

        // Assert
        Assert.Equal((0, 1), (early, onTime));
        Assert.Equal(TransactionStatus.Paid, (await harness.FindTransactionAsync(transactionId)).Status);
    }

    [Fact]
    public async Task ADebtAnAccountOwes_IsNotScheduledOnTheCardOfTheUserWhoPlacedIt()
    {
        // Arrange: a buyer ordered for their account, which owes the debt and keeps no payment method. The buyer keeps one.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        KeepDefault(harness, _user, "buyers-own-card", "4242");
        var transactionId = await SeedDebtAsync(harness, charge: null, transaction =>
        {
            transaction.OwnerId = _user.Id;
            transaction.OwnerKind = CustomerOwnerKind.Authenticated;
            transaction.SetPayer(_account);
        });

        // Act
        var scheduled = await ScheduleAsync(harness, transactionId, savedPaymentMethodId: null);

        // Assert
        Assert.False(scheduled.Succeeded);
        Assert.Null((await harness.FindTransactionAsync(transactionId)).AutoCharge);
    }

    [Fact]
    public async Task AScheduledCharge_ThatNamedNoPaymentMethod_ChargesTheDefaultOfItsDay()
    {
        // Arrange: the invoice is scheduled while one card is the default, and another is made the default before its day.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        KeepDefault(harness, _user, "card-1", "4242");
        var transactionId = await SeedDebtAsync(harness, charge: null);
        var scheduled = await ScheduleAsync(harness, transactionId, savedPaymentMethodId: null);
        KeepDefault(harness, _user, "card-2", "1881");
        harness.ChargeOutcomes.Enqueue(SavedPaymentMethodChargeStatus.Declined);

        // Act
        await ChargeAsync(harness, transactionId);

        // Assert: the new default is charged, and is the card the transaction names from now on.
        Assert.True(scheduled.Succeeded, string.Join(" ", scheduled.Errors));
        Assert.Equal(["card-2"], harness.ChargedCards);
        Assert.Contains("1881", (await harness.FindTransactionAsync(transactionId)).AutoCollection.PaymentMethodDescription, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AScheduledCharge_ThatNamedNoPaymentMethod_IsHandedOver_WhenTheLastOneWasRemoved()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        KeepDefault(harness, _user, "card-1", "4242");
        var transactionId = await SeedDebtAsync(harness, charge: null);
        await ScheduleAsync(harness, transactionId, savedPaymentMethodId: null);
        harness.SavedCards.Setup(store => store.GetDefaultAsync(_user, It.IsAny<CancellationToken>())).ReturnsAsync((CustomerPaymentMethod)null);
        harness.ChargeOutcomes.Enqueue(SavedPaymentMethodChargeStatus.NotCharged);

        // Act
        var charged = await ChargeAsync(harness, transactionId);

        // Assert: the removed card is not charged, and the payer pays the balance themselves.
        Assert.True(charged.HandedOver);
        Assert.DoesNotContain("card-1", harness.ChargedCards);
        Assert.Null((await harness.FindTransactionAsync(transactionId)).AutoCharge);
    }

    [Fact]
    public async Task ADefaultRemovedAsItIsCharged_IsReplacedByTheOneThatFollows()
    {
        // Arrange: the default is removed after it was looked up, so charging it is refused, and another card follows.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var removed = KeepDefault(harness, _user, "card-1", "4242");
        var transactionId = await SeedDebtAsync(harness, charge: null);
        await ScheduleAsync(harness, transactionId, savedPaymentMethodId: null);
        var next = KeepDefault(harness, _user, "card-2", "1881");
        harness.SavedCards.SetupSequence(store => store.GetDefaultAsync(_user, It.IsAny<CancellationToken>())).ReturnsAsync(removed).ReturnsAsync(next);
        harness.ChargeOutcomes.Enqueue(SavedPaymentMethodChargeStatus.NotCharged);

        // Act
        var charged = await ChargeAsync(harness, transactionId);

        // Assert
        Assert.Equal(["card-1", "card-2"], harness.ChargedCards);
        Assert.False(charged.HandedOver);
        var transaction = await harness.FindTransactionAsync(transactionId);
        Assert.Equal(TransactionStatus.Paid, transaction.Status);
        Assert.Contains("1881", transaction.AutoCollection.PaymentMethodDescription, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AScheduledCharge_ThatNamedAPaymentMethod_KeepsIt_WhateverTheDefaultBecomes()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var named = KeepDefault(harness, _user, "card-1", "4242");
        harness.SavedCards.Setup(store => store.FindByIdAsync("card-1", It.IsAny<CancellationToken>())).ReturnsAsync(named);
        var transactionId = await SeedDebtAsync(harness, charge: null);
        var scheduled = await ScheduleAsync(harness, transactionId, "card-1");
        KeepDefault(harness, _user, "card-2", "1881");

        // Act
        await ChargeAsync(harness, transactionId);

        // Assert
        Assert.True(scheduled.Succeeded, string.Join(" ", scheduled.Errors));
        Assert.Equal(["card-1"], harness.ChargedCards);
    }

    private static readonly PartyRef _user = new(PartyKinds.User, "user-1");
    private static readonly PartyRef _account = new(PartyKinds.Account, "account-1");

    private static CustomerPaymentMethod KeepDefault(InvoicingTestHarness harness, PartyRef owner, string id, string last4)
    {
        var method = new CustomerPaymentMethod
        {
            ItemId = id,
            Owner = owner,
            PaymentMethod = new SavedPaymentMethod { ProviderKey = "test", Brand = "visa", Last4 = last4, ExpirationMonth = 12, ExpirationYear = 2030 },
            IsDefault = true,
        };

        harness.SavedCards.Setup(store => store.GetDefaultAsync(owner, It.IsAny<CancellationToken>())).ReturnsAsync(method);

        return method;
    }

    private static Task<SavedPaymentMethodChargeResult> ScheduleAsync(InvoicingTestHarness harness, string transactionId, string savedPaymentMethodId)
        => harness.InScopeAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ScheduleAsync(transactionId, savedPaymentMethodId, InvoicingTestHarness.Now.AddDays(3), TestContext.Current.CancellationToken));

    // An issued invoice's debt, given the charge a module sets on the transaction it owns.
    private static async Task<string> SeedDebtAsync(InvoicingTestHarness harness, TransactionAutoCharge charge, Action<Transaction> configure = null)
    {
        var draft = await harness.CreateDraftAsync(invoice => invoice.BillTo = new DocumentParty
        {
            Party = new PartyRef(PartyKinds.User, "user-1"),
            Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" },
        });
        var issued = await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));

        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

        await harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<ITransactionManager>();
            var transaction = await manager.FindByIdAsync(issued.Invoice.TransactionId, TestContext.Current.CancellationToken);

            transaction.AutoCharge = charge;
            configure?.Invoke(transaction);
            await manager.UpdateAsync(transaction, data: null, TestContext.Current.CancellationToken);
            await services.GetRequiredService<global::YesSql.ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

            return true;
        });

        return issued.Invoice.TransactionId;
    }

    private static Task<SavedPaymentMethodChargeResult> ChargeAsync(InvoicingTestHarness harness, string transactionId)
        => harness.InScopeAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeAsync(transactionId, TestContext.Current.CancellationToken));

    private static Task<int> SweepAsync(InvoicingTestHarness harness, DateTime utcNow)
        => harness.InScopeAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeDueAsync(utcNow, TestContext.Current.CancellationToken));
}
