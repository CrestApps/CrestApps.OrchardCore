using System.Globalization;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.Tests.AchOrigination;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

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
    public async Task Site_UsesTheFixtureClock()
    {
        var clock = await _site.InTenantAsync(services => Task.FromResult(services.GetRequiredService<IClock>()));

        Assert.Same(_site.Clock, clock);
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

        // And only now the customer gets a receipt, once.
        Assert.Single(_site.Messages.Of(TransactionEmailKinds.PaymentReceipt, invoice.TransactionId));
    }

    [Theory]
    [InlineData(100, TransactionStatus.Paid, new int[0])]
    [InlineData(40, TransactionStatus.PartiallyPaid, new[] { 60 })]
    public async Task AnInvoicePaidAnotherWayMeanwhile_IsNotCollected_AndOnlyTheRestIsAskedForAgain(int paid, TransactionStatus expected, int[] next)
    {
        // Arrange: the debit waits for a bank file, and a check arrives.
        var cancellationToken = TestContext.Current.CancellationToken;
        var invoice = await _site.IssueInvoiceAsync();

        await ChargeAsync(invoice);
        await _site.InTenantAsync(async services =>
        {
            var recorded = await services.GetRequiredService<ITransactionCommandService>().RecordOfflinePaymentAsync(invoice.TransactionId, paid, "Check 1001", null, cancellationToken);

            Assert.True(recorded.Succeeded, string.Join(" ", recorded.Errors));
        });

        // Act
        var debit = Assert.Single(await DebitsAsync(invoice));
        var made = await _site.InTenantAsync(services => services.GetRequiredService<IBankDebitService>().CreateFileAsync(
            new BankDebitFileRequest { OriginatorId = _site.OriginatorId, DebitIds = [debit.ItemId] },
            cancellationToken));

        await TellAsync();
        await ChargeAsync(invoice);

        // Assert: the rest is a debit of its own, for what the invoice says it owes now.
        Assert.Null(made.FileId);

        var debits = await DebitsAsync(invoice);
        var ended = Assert.Single(debits, entry => entry.ItemId == debit.ItemId);

        Assert.Equal(next.Select(amount => (BankDebitStatus.Created, (decimal)amount)), debits.Where(entry => entry.ItemId != debit.ItemId).Select(entry => (entry.Status, entry.Amount)));

        Assert.Equal((BankDebitStatus.Canceled, BankDebitFailure.NoLongerOwed, true), (ended.Status, ended.Failure, ended.NeedsReview));
        Assert.Equal((expected, (decimal)paid), await StateAsync(invoice));
    }

    [Fact]
    public async Task AnInvoicePaidAnotherWay_WhileTheBankHasTheDebit_AsksAPersonToGiveOneBack()
    {
        // Arrange
        var invoice = await _site.IssueInvoiceAsync();

        await ChargeAsync(invoice);
        await SendAsync(invoice);
        await _site.InTenantAsync(async services =>
        {
            var recorded = await services.GetRequiredService<ITransactionCommandService>().RecordOfflinePaymentAsync(invoice.TransactionId, 100m, "Check 1002", null, TestContext.Current.CancellationToken);

            Assert.True(recorded.Succeeded, string.Join(" ", recorded.Errors));
        });

        // Act
        await PassAsync(TimeSpan.FromDays(17));

        // Assert
        Assert.Equal(BankDebitStatus.Cleared, Assert.Single(await DebitsAsync(invoice)).Status);
        Assert.Equal(TransactionStatus.Paid, (await StateAsync(invoice)).Status);
        Assert.NotEmpty(await IssuesAsync(invoice));
    }

    [Fact]
    public async Task AfterThePayersBankCorrectsTheAccount_ThePaymentMethodAsksForANewAuthorization()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var invoice = await _site.IssueInvoiceAsync();

        await ChargeAsync(invoice);
        await SendAsync(invoice);

        async Task<(BankAccountStatus Status, string MethodId, string Last4)> ReadAsync()
            => await _site.InTenantAsync(async services =>
            {
                var account = await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(invoice.BankAccountId, cancellationToken);
                var method = Assert.Single(await services.GetRequiredService<ISavedPaymentMethodStore>().ListAsync(account.Owner, cancellationToken));

                return (account.Status, method.ItemId, method.PaymentMethod.Last4);
            });

        var before = await ReadAsync();

        // A bank corrects an account days after it got the debit.
        _site.Clock.Advance(TimeSpan.FromDays(1));

        // Act
        await _site.InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<IBankAccountManager>();
            var account = await manager.FindByIdAsync(invoice.BankAccountId, cancellationToken);

            Assert.Empty(services.GetRequiredService<IBankAccountService>().ApplyCorrection(account, null, "5551230987", null));
            await manager.UpdateAsync(account, cancellationToken: cancellationToken);
        });

        // Assert: the debit the bank has goes on, and the next one needs a signature for the new numbers.
        var after = await ReadAsync();

        Assert.Equal((BankAccountStatus.Verified, "0987"), (after.Status, after.Last4));
        Assert.NotEqual(before.MethodId, after.MethodId);
        Assert.Null(Assert.Single(await DebitsAsync(invoice)).ReviewNote);
        await PassAsync(TimeSpan.FromDays(17));
        Assert.Equal((TransactionStatus.Paid, 100m), await StateAsync(invoice));
    }

    [Fact]
    public async Task ACheckWhoseDepositsWereNeverSent_StartsAgain_WithoutTheOldDeposits()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var owner = new PartyRef(PartyKinds.Account, "late-deposits");
        var id = await _site.AddAccountAsync("Checking", "7766554433", owner);

        async Task StartAsync()
            => await _site.InTenantAsync(async services =>
            {
                var account = await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(id, cancellationToken);
                var started = await services.GetRequiredService<IBankAccountService>().StartVerificationAsync(account, BankDebitsConstants.SmallDepositsVerifier, cancellationToken);

                Assert.True(started.Succeeded, started.Message);
            });

        await StartAsync();

        // Act
        _site.Clock.Advance(TimeSpan.FromDays(20));
        await StartAsync();

        // Assert: two of the four go out.
        var deposits = await _site.InTenantAsync(async services => (await services.GetRequiredService<IDisbursementManager>().GetAllAsync(cancellationToken)).Where(entry => entry.DestinationBankAccountId == id).ToArray());

        Assert.Equal((2, 2), (deposits.Count(deposit => deposit.Status == DisbursementStatus.Canceled), deposits.Count(deposit => deposit.Status == DisbursementStatus.Pending)));
        Assert.Equal(BankAccountStatus.VerificationSent, (await _site.InTenantAsync(services => services.GetRequiredService<IBankAccountManager>().FindByIdAsync(id, cancellationToken).AsTask())).Status);
    }

    [Fact]
    public async Task AChargeThatMovesToAPeriodWithoutRoom_IsToldFromOneThatIsNotAllowed()
    {
        // Arrange
        var payer = new PartyRef(PartyKinds.Account, "monthly");

        await _site.AuthorizeAsync(payer, "Monthly Ltd", "method-monthly", "1234", PaymentAuthorizationFrequency.Monthly);
        Assert.True((await ReserveAsync(payer, "monthly-1", 50m)).Succeeded);
        _site.Clock.Advance(TimeSpan.FromDays(32));
        Assert.True((await ReserveAsync(payer, "monthly-2", 50m)).Succeeded);

        // Act
        var late = await ReserveAsync(payer, "monthly-1", 50m);
        var another = await ReserveAsync(payer, "monthly-1", 60m);

        // Assert
        Assert.Equal((false, true), (late.Succeeded, late.IsLimitReached));
        Assert.Equal((false, false), (another.Succeeded, another.IsLimitReached));
    }

    [Fact]
    public async Task AnAccountThatIsCheckedAgain_KeepsWhatThePayerAllowed_AndItsChargeWaits()
    {
        // Arrange
        var invoice = await _site.IssueInvoiceAsync();
        var before = await MethodAsync(invoice);

        await SetStatusAsync(invoice, BankAccountStatus.Unverified);

        // Act 1
        var charged = await ChargeAsync(invoice);

        // Assert 1: nothing is taken, and the charge stays scheduled.
        var meanwhile = await MethodAsync(invoice);

        Assert.Equal(SavedPaymentMethodChargeStatus.Failed, charged.ChargeStatus);
        Assert.False(charged.HandedOver);
        Assert.NotNull(charged.NextAttemptUtc);
        Assert.Empty(await DebitsAsync(invoice));
        Assert.Equal((before.ItemId, true, true), (meanwhile.ItemId, meanwhile.IsDefault, meanwhile.PaymentMethod.IsSuspended));

        // Act 2: nobody signs again.
        await SetStatusAsync(invoice, BankAccountStatus.Verified);
        await ChargeAsync(invoice);

        // Assert 2
        var after = await MethodAsync(invoice);

        Assert.Equal((before.ItemId, true, false), (after.ItemId, after.IsDefault, after.PaymentMethod.IsSuspended));
        Assert.Equal(invoice.AuthorizationId, Assert.Single(await DebitsAsync(invoice)).AuthorizationId);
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

    [Fact]
    public async Task AnAccountThatIsAddedAndCheckedInOneRequest_IsVerifiedWithTheAmountsOfItsDeposits()
    {
        // Arrange: like a customer who adds an account, whose deposits are sent in the same request.
        var cancellationToken = TestContext.Current.CancellationToken;
        var owner = new PartyRef(PartyKinds.Account, "one-request");
        var id = await _site.InTenantAsync(async services =>
        {
            var account = await BankDebitsFixture.AddAccountAsync(services, "Checking", "6677889900", owner);
            var started = await services.GetRequiredService<IBankAccountService>().StartVerificationAsync(account, BankDebitsConstants.SmallDepositsVerifier, cancellationToken);

            Assert.True(started.Succeeded, started.Message);

            return account.ItemId;
        });

        // Act
        var amounts = await _site.InTenantAsync(async services =>
        {
            var disbursements = services.GetRequiredService<IDisbursementService>();
            var deposits = (await services.GetRequiredService<IDisbursementManager>().GetAllAsync(cancellationToken)).Where(entry => entry.DestinationBankAccountId == id).ToArray();
            var today = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);
            var (batch, problems) = await disbursements.CreateBatchAsync(
                DisbursementsConstants.Providers.Nacha,
                [.. deposits.Select(deposit => deposit.ItemId)],
                services.GetRequiredService<IBankingCalendar>().NextBusinessDay(today),
                cancellationToken: cancellationToken);

            Assert.Empty(problems);
            Assert.Empty(await disbursements.ReleaseBatchAsync(batch, cancellationToken));

            return deposits.Select(deposit => deposit.Amount).ToArray();
        });
        var state = await _site.InTenantAsync(async services => await services.GetRequiredService<IBankAccountCheckService>().GetStateAsync(await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(id, cancellationToken), cancellationToken));
        var confirmed = await _site.InTenantAsync(services => services.GetRequiredService<IBankAccountCheckService>().ConfirmAsync(id, amounts[1], amounts[0], cancellationToken));

        // Assert
        Assert.True(state?.CanConfirm);
        Assert.True(confirmed.Succeeded, confirmed.Message);
        Assert.Equal(BankAccountStatus.Verified, (await _site.InTenantAsync(services => services.GetRequiredService<IBankAccountManager>().FindByIdAsync(id, cancellationToken).AsTask())).Status);
    }

    private Task<PaymentAuthorizationReservation> ReserveAsync(PartyRef payer, string key, decimal amount)
        => _site.InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().ReserveAsync(new PaymentAuthorizationQuery
        {
            Payer = payer,
            Rail = PaymentAuthorizationsConstants.Rails.BankDebit,
            MethodReference = "method-monthly",
            Amount = amount,
            Currency = "USD",
        }, key, TestContext.Current.CancellationToken));

    // In a request of its own, as staff do it.
    private Task SetStatusAsync(BankInvoice invoice, BankAccountStatus status)
        => _site.InTenantAsync(async services =>
        {
            var account = await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(invoice.BankAccountId, TestContext.Current.CancellationToken);

            Assert.True(await services.GetRequiredService<IBankAccountService>().ChangeStatusAsync(account, status, "Checked again", cancellationToken: TestContext.Current.CancellationToken));
        });

    private Task<CustomerPaymentMethod> MethodAsync(BankInvoice invoice)
        => _site.InTenantAsync(async services =>
        {
            var account = await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(invoice.BankAccountId, TestContext.Current.CancellationToken);

            return Assert.Single(await services.GetRequiredService<ISavedPaymentMethodStore>().ListAsync(account.Owner, TestContext.Current.CancellationToken));
        });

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

        // The debit's own payment is under way, and its balance still allows it to leave the site.
        Assert.NotNull(await _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().DownloadAsync(made.FileId, TestContext.Current.CancellationToken)));

        var sent = await _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().MarkTransmittedAsync(made.FileId, "pat"));

        Assert.True(sent.Succeeded, sent.Message);
        await TellAsync();
    }

    private async Task PassAsync(TimeSpan time)
    {
        _site.Clock.Advance(time);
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
