using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// An invoice that takes over a debt already on the ledger is issued only when it bills the party that owes the debt:
/// otherwise the invoice would name one party while the debt, its reminders and its automatic charges stay with another.
/// </summary>
public sealed class InvoiceBillToChangeTests
{
    private static readonly PartyRef _accountA = new(PartyKinds.Account, "account-a");
    private static readonly PartyRef _accountB = new(PartyKinds.Account, "account-b");
    private static readonly PartyRef _user = new(PartyKinds.User, "user-1");
    private static readonly PartyRef _customer = new(PartyKinds.Customer, "customer-1");

    [Fact]
    public async Task IssueAsync_BillingNoOneOnFile_BillsWhoOwesTheDebt()
    {
        // Arrange: a debt account A owes, on a draft with only a name and an e-mail, such as an imported one.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var (invoiceId, transactionId) = await SeedDraftAsync(harness, _accountA, billTo: default);

        // Act
        var issued = await harness.RunAsync(commands => commands.IssueAsync(invoiceId, TestContext.Current.CancellationToken));

        // Assert: the account sees the invoice, which keeps the contact it was given, and still owes the debt.
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

        var invoice = await harness.FindInvoiceAsync(invoiceId);
        Assert.Equal((_accountA, "ap@fabrikam.example"), (invoice.BillTo.Party, invoice.BillTo.Contact.Email));
        Assert.Equal(_accountA, (await harness.FindTransactionAsync(transactionId)).GetPayer());
    }

    [Fact]
    public async Task IssueAsync_BillingSomeoneElseThanWhoOwesTheDebt_IsRefused_AndChangesNothing()
    {
        // Arrange: a debt account A owes, on a draft whose bill-to staff changed to account B.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var (invoiceId, transactionId) = await SeedDraftAsync(harness, _accountA, _accountB);

        // Act
        var issued = await harness.RunAsync(commands => commands.IssueAsync(invoiceId, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(issued.Succeeded);
        Assert.Contains("owed by", Assert.Single(issued.Errors), StringComparison.Ordinal);

        var transaction = await harness.FindTransactionAsync(transactionId);
        Assert.Equal(_accountA, transaction.GetPayer());
        Assert.Null(transaction.InvoiceNumber);
        Assert.Equal(InvoiceStatus.Draft, (await harness.FindInvoiceAsync(invoiceId)).Status);
    }

    [Fact]
    public async Task IssueAsync_BillingAnotherParty_ForADebtItsUserOwes_IsRefused()
    {
        // Arrange: the debt records no payer of its own, so its signed-in owner owes it.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var (invoiceId, transactionId) = await SeedDraftAsync(harness, payer: default, _accountB, _user.Id);

        // Act
        var issued = await harness.RunAsync(commands => commands.IssueAsync(invoiceId, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(issued.Succeeded);
        Assert.Equal(_user, (await harness.FindTransactionAsync(transactionId)).GetPayer());
    }

    [Fact]
    public async Task IssueAsync_BillingWhoOwesTheDebt_IsIssued()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var (invoiceId, transactionId) = await SeedDraftAsync(harness, _accountA, new PartyRef("account", _accountA.Id));

        // Act
        var issued = await harness.RunAsync(commands => commands.IssueAsync(invoiceId, TestContext.Current.CancellationToken));

        // Assert: party kinds compare without case, and the debt keeps the payer it had.
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        Assert.Equal(_accountA, (await harness.FindTransactionAsync(transactionId)).GetPayer());
    }

    [Fact]
    public async Task IssueAsync_BillingAGuestsDebt_ToAParty_MakesThatPartyThePayer()
    {
        // Arrange: a guest's debt names nobody the store knows.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var (invoiceId, transactionId) = await SeedDraftAsync(harness, payer: default, _accountB);

        // Act
        var issued = await harness.RunAsync(commands => commands.IssueAsync(invoiceId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        Assert.Equal(_accountB, (await harness.FindTransactionAsync(transactionId)).GetPayer());
    }

    [Fact]
    public async Task IssueAsync_BillingTheCustomerRecordOfTheUserWhoOwesTheDebt_IsIssued()
    {
        // Arrange: the customer record is the user's own, so both name one person.
        var profiles = new Mock<IPartyBillingProfileService>();
        profiles.Setup(service => service.GetAsync(_customer, It.IsAny<CancellationToken>())).ReturnsAsync(new PartyBillingProfile { PaymentMethodOwner = _user });
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddSingleton(profiles.Object));
        var (invoiceId, transactionId) = await SeedDraftAsync(harness, _user, _customer, _user.Id);

        // Act
        var issued = await harness.RunAsync(commands => commands.IssueAsync(invoiceId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        Assert.Equal(_user, (await harness.FindTransactionAsync(transactionId)).GetPayer());
    }

    // A 100 USD debt on the ledger, and a draft of 100 USD that takes it over.
    private static async Task<(string InvoiceId, string TransactionId)> SeedDraftAsync(InvoicingTestHarness harness, PartyRef payer, PartyRef billTo, string ownerUserId = null)
    {
        var transactionId = await harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<ITransactionManager>();
            var transaction = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            transaction.Title = "Order 1001";
            transaction.OwnerId = ownerUserId ?? "guest-1";
            transaction.OwnerKind = ownerUserId is null ? CustomerOwnerKind.Guest : CustomerOwnerKind.Authenticated;
            transaction.SetPayer(payer);
            transaction.Currency = "USD";
            transaction.Amount = 100m;
            transaction.TotalAmount = 100m;
            transaction.Status = TransactionStatus.Outstanding;
            transaction.CreatedUtc = InvoicingTestHarness.Now;
            transaction.UpdatedUtc = InvoicingTestHarness.Now;

            await manager.CreateAsync(transaction, TestContext.Current.CancellationToken);

            return transaction.ItemId;
        });

        var draft = await harness.CreateDraftAsync(invoice =>
        {
            invoice.TransactionId = transactionId;
            invoice.BillTo = new DocumentParty
            {
                Party = billTo,
                Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" },
            };
        });

        return (draft.ItemId, transactionId);
    }
}
