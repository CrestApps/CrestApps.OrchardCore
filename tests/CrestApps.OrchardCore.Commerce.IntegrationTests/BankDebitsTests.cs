using System.Globalization;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.Tests.AchOrigination;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// An invoice paid from a bank account on a real site: the debit, the file for the bank, the time it takes to clear, and the
/// bank's return before and after it.
/// </summary>
public sealed class BankDebitsTests : IClassFixture<BankDebitsFixture>
{
    private static int _returns;

    private readonly BankDebitsFixture _site;

    public BankDebitsTests(BankDebitsFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task AnInvoice_IsPaidOnce_AndOnlyAfterTheDebitCleared()
    {
        // Arrange
        var invoice = await _site.IssueInvoiceAsync();

        // Act 1: charged twice, as a second worker or a repeated click would.
        var charged = await ChargeAsync(invoice);
        await ChargeAsync(invoice);

        // Assert 1
        var debit = Assert.Single(await DebitsAsync(invoice));

        Assert.Equal(SavedPaymentMethodChargeStatus.Pending, charged.ChargeStatus);
        Assert.Equal((BankDebitStatus.Created, 100m, "CCD"), (debit.Status, debit.Amount, debit.SecCode));
        Assert.Equal(invoice.AuthorizationId, debit.AuthorizationId);
        Assert.Equal((TransactionStatus.Outstanding, 0m), await StateAsync(invoice));

        // Act 2: the file goes to the bank and the money moves.
        await SendAsync(invoice);
        await PassAsync(TimeSpan.FromDays(5));

        // Assert 2: still not paid.
        Assert.Equal(BankDebitStatus.Settling, Assert.Single(await DebitsAsync(invoice)).Status);
        Assert.Equal((TransactionStatus.Outstanding, 0m), await StateAsync(invoice));

        // Act 3
        await PassAsync(TimeSpan.FromDays(12));

        // Assert 3
        Assert.Equal(BankDebitStatus.Cleared, Assert.Single(await DebitsAsync(invoice)).Status);
        Assert.Equal((TransactionStatus.Paid, 100m), await StateAsync(invoice));
        Assert.Empty(await IssuesAsync(invoice));
    }

    [Fact]
    public async Task ADebitTheAccountHolderDidNotAllow_EndsTheAuthorization_AndTheInvoiceStaysOwed()
    {
        // Arrange
        var invoice = await _site.IssueInvoiceAsync();

        await ChargeAsync(invoice);
        await SendAsync(invoice);
        await PassAsync(TimeSpan.FromDays(4));

        // Act
        await ReturnAsync(invoice, "R10");

        // Assert
        var debit = Assert.Single(await DebitsAsync(invoice));

        Assert.Equal((BankDebitStatus.Returned, BankDebitFailure.AuthorizationRevoked, true), (debit.Status, debit.Failure, debit.NeedsReview));
        Assert.Equal((TransactionStatus.Outstanding, 0m), await StateAsync(invoice));
        Assert.Equal(PaymentAuthorizationStatus.Revoked, (await _site.InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().FindAsync(invoice.AuthorizationId, TestContext.Current.CancellationToken))).Status);

        // Nothing charges it again by itself.
        await ChargeAsync(invoice);
        Assert.Single(await DebitsAsync(invoice));
    }

    [Fact]
    public async Task AReturnAfterClearing_ReopensTheInvoice_AndTellsAPerson()
    {
        // Arrange
        var invoice = await _site.IssueInvoiceAsync();

        await ChargeAsync(invoice);
        await SendAsync(invoice);
        await PassAsync(TimeSpan.FromDays(5));
        await PassAsync(TimeSpan.FromDays(12));
        Assert.Equal((TransactionStatus.Paid, 100m), await StateAsync(invoice));

        // Act: the bank sends the same return twice.
        await ReturnAsync(invoice, "R02");
        await ReturnAsync(invoice, "R02");

        // Assert
        Assert.Equal((TransactionStatus.Outstanding, 0m), await StateAsync(invoice));

        var issue = Assert.Single(await IssuesAsync(invoice), entry => entry.Kind == PaymentIssueKinds.PaymentReturned);

        Assert.Equal(100m, issue.Amount);
        Assert.Equal(BankAccountStatus.Failed, (await _site.InTenantAsync(services => services.GetRequiredService<IBankAccountManager>().FindByIdAsync(invoice.BankAccountId, TestContext.Current.CancellationToken).AsTask())).Status);
    }

    [Fact]
    public async Task AskingForSmallDeposits_MakesTwo_AndKeepsOneCopyOfTheAccount()
    {
        // Arrange: making the deposits saves the unit of work, which once left a second copy of the account.
        var cancellationToken = TestContext.Current.CancellationToken;
        var owner = new PartyRef(PartyKinds.Account, "small-deposits");
        var id = await _site.AddAccountAsync("Checking", "4455667788", owner);

        // Act
        await _site.InTenantAsync(async services =>
        {
            var account = await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(id, cancellationToken);
            var started = await services.GetRequiredService<IBankAccountService>().StartVerificationAsync(account, BankDebitsConstants.SmallDepositsVerifier, cancellationToken);

            Assert.True(started.Succeeded, started.Message);
        });

        // Assert
        await _site.InTenantAsync(async services =>
        {
            var account = Assert.Single(await services.GetRequiredService<IBankAccountManager>().GetAllAsync(cancellationToken), entry => entry.ItemId == id);
            var deposits = (await services.GetRequiredService<IDisbursementManager>().GetAllAsync(cancellationToken)).Where(entry => entry.DestinationBankAccountId == id).ToArray();

            Assert.Equal(BankAccountStatus.VerificationSent, account.Status);
            Assert.Equal(2, deposits.Length);
            Assert.All(deposits, deposit => Assert.InRange(deposit.Amount, 0.01m, 0.99m));
        });
    }

    private Task<SavedPaymentMethodChargeResult> ChargeAsync(BankInvoice invoice)
        => _site.InTenantAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeAsync(invoice.TransactionId, TestContext.Current.CancellationToken));

    private Task<BankDebit[]> DebitsAsync(BankInvoice invoice)
        => _site.InTenantAsync(async services => (await services.GetRequiredService<IBankDebitStore>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(debit => debit.Source.Id == invoice.TransactionId)
            .ToArray());

    private Task<(TransactionStatus Status, decimal Paid)> StateAsync(BankInvoice invoice)
        => _site.InTenantAsync(async services =>
        {
            var transaction = await services.GetRequiredService<ITransactionManager>().FindByIdAsync(invoice.TransactionId, TestContext.Current.CancellationToken);

            return (transaction.Status, transaction.AmountPaid);
        });

    private Task<PaymentIssue[]> IssuesAsync(BankInvoice invoice)
        => _site.InTenantAsync(async services => (await services.GetRequiredService<IPaymentIssueStore>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(issue => issue.ReferenceId == invoice.TransactionId)
            .ToArray());

    // The debit of this invoice alone, so tests don't put each other's in a file.
    private async Task SendAsync(BankInvoice invoice)
    {
        var debit = Assert.Single(await DebitsAsync(invoice));
        var made = await _site.InTenantAsync(services => services.GetRequiredService<IBankDebitService>().CreateFileAsync(
            new BankDebitFileRequest { OriginatorId = _site.OriginatorId, DebitIds = [debit.ItemId] },
            TestContext.Current.CancellationToken));

        Assert.True(made.Count == 1, string.Join(' ', made.Problems));

        var sent = await _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().MarkTransmittedAsync(made.FileId, "pat"));

        Assert.True(sent.Succeeded, sent.Message);
        await TellAsync();
    }

    private async Task PassAsync(TimeSpan time)
    {
        _site.Clock.Ahead += time;
        await _site.RunTaskAsync("BankDebitClearingBackgroundTask");
        await TellAsync();
    }

    private async Task ReturnAsync(BankInvoice invoice, string code)
    {
        var debit = Assert.Single(await DebitsAsync(invoice));
        var number = Interlocked.Increment(ref _returns).ToString("D7", CultureInfo.InvariantCulture);

        await _site.InTenantAsync(services => services.GetRequiredService<IAchReturnService>().ImportAsync(new AchReturnImportRequest
        {
            Content = AchReturnFiles.Build(new AchReturnFiles.Line(debit.Current.TraceNumber, code, 100_00, IsDebit: true, BankTrace: "02100002" + number)),
            FileName = $"returns-{number}.txt",
        }, TestContext.Current.CancellationToken));
        await TellAsync();
    }

    // The change of a debit is told by a queue, and what hears of it can make another change.
    private async Task TellAsync()
    {
        for (var round = 0; round < 3; round++)
        {
            await _site.RunTaskAsync("BankDebitWorkBackgroundTask");
        }
    }
}
