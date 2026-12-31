using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// An overdue invoice charged to a bank account, whose bank takes days: nothing chases the customer meanwhile, and the
/// invoice follows whatever the bank says at the end.
/// </summary>
public sealed class LatePaymentsTests : IClassFixture<LatePaymentsFixture>
{
    private const string ReminderTask = "TransactionReminderBackgroundTask";
    private const string ChargeTask = "SavedPaymentMethodChargeBackgroundTask";

    private readonly LatePaymentsFixture _site;

    public LatePaymentsTests(LatePaymentsFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task APaymentBeingProcessed_PausesTheReminders_AndTheLateFee_UntilItClears()
    {
        // Arrange
        await EnsureLateFeePolicyAsync();
        var invoice = await _site.IssueOverdueInvoiceAsync();

        // Act 1: charged, and the hourly and daily work runs while the bank settles it.
        var charged = await ChargeAsync(invoice);
        await _site.RunTaskAsync(ReminderTask);
        await _site.RunTaskAsync(ChargeTask);
        await AssessLateFeesAsync();

        // Assert 1: nothing is paid, chased or charged extra, and the charge keeps its schedule.
        Assert.Equal(SavedPaymentMethodChargeStatus.Pending, charged.ChargeStatus);

        var attemptId = Assert.Single(DebitsOf(invoice));
        var transaction = await FindTransactionAsync(invoice);
        Assert.Equal((TransactionStatus.Outstanding, 0m, attemptId), (transaction.Status, transaction.AmountPaid, transaction.AutoCharge?.ProcessingAttemptId));
        Assert.DoesNotContain(invoice.TransactionId, _site.Ledger.Overdue);
        Assert.Empty(await ListDebitNotesAsync(invoice));
        Assert.Equal(attemptId, (await _site.InTenantAsync(services => services.GetRequiredService<IPaymentsInFlight>().FindAsync(invoice.TransactionId, TestContext.Current.CancellationToken)))?.ItemId);

        // Act 2: it clears, and the bank says so twice.
        _site.Bank.Settle(attemptId, PaymentStatus.Succeeded);
        var first = await ReportAsync((resolution, payment) => resolution.ClearedAsync(payment, TestContext.Current.CancellationToken), attemptId);
        var second = await ReportAsync((resolution, payment) => resolution.ClearedAsync(payment, TestContext.Current.CancellationToken), attemptId);

        // Assert 2: paid once, with one receipt.
        Assert.Equal((PaymentResolutionStatus.Applied, PaymentResolutionStatus.AlreadyApplied), (first.Status, second.Status));
        transaction = await FindTransactionAsync(invoice);
        Assert.Equal((TransactionStatus.Paid, 100m), (transaction.Status, transaction.AmountPaid));
        Assert.Null(transaction.AutoCharge);
        Assert.Single(_site.Ledger.Paid, id => id == invoice.TransactionId);
        Assert.Single(DebitsOf(invoice));
    }

    [Fact]
    public async Task APaymentThatFailedForNow_IsTriedAgainTheNextDay()
    {
        // Arrange
        var invoice = await _site.IssueOverdueInvoiceAsync();
        await ChargeAsync(invoice);
        var attemptId = Assert.Single(DebitsOf(invoice));
        _site.Bank.Settle(attemptId, PaymentStatus.Failed, PaymentFailureKinds.Retryable, "Insufficient funds");

        // Act
        var reported = await ReportAsync((resolution, payment) => resolution.FailedAsync(payment, TestContext.Current.CancellationToken), attemptId);
        await _site.RunTaskAsync(ChargeTask);

        // Assert: scheduled for tomorrow, so the task charges nothing now.
        Assert.Equal(PaymentResolutionStatus.Applied, reported.Status);

        var charge = (await FindTransactionAsync(invoice)).AutoCharge;
        Assert.Equal((1, "Insufficient funds", (string)null), (charge.Attempts, charge.LastFailure, charge.ProcessingAttemptId));
        Assert.InRange(charge.NextAttemptUtc, DateTime.UtcNow.AddHours(23), DateTime.UtcNow.AddHours(25));
        Assert.Single(DebitsOf(invoice));
        Assert.Empty(await ListIssuesAsync(invoice));

        // Act: the next day.
        await ChargeAsync(invoice);

        // Assert: a new debit, and only now that the first one has failed.
        Assert.Equal(2, DebitsOf(invoice).Distinct().Count());
    }

    [Fact]
    public async Task APaymentFromAnAccountThatCannotBeCharged_IsNotTriedAgain_AndAPersonIsTold()
    {
        // Arrange
        await EnsureLateFeePolicyAsync();
        var invoice = await _site.IssueOverdueInvoiceAsync();
        await ChargeAsync(invoice);
        var attemptId = Assert.Single(DebitsOf(invoice));
        _site.Bank.Settle(attemptId, PaymentStatus.Failed, PaymentFailureKinds.MethodInvalid, "Account closed");

        // Act
        await ReportAsync((resolution, payment) => resolution.FailedAsync(payment, TestContext.Current.CancellationToken), attemptId);
        await _site.RunTaskAsync(ChargeTask);
        await _site.RunTaskAsync(ReminderTask);
        await AssessLateFeesAsync();

        // Assert: the customer is asked for another payment method, and the invoice is overdue like any other.
        Assert.Null((await FindTransactionAsync(invoice)).AutoCharge);
        Assert.Single(DebitsOf(invoice));

        var issue = Assert.Single(await ListIssuesAsync(invoice));
        Assert.Equal((PaymentIssueKinds.AutoChargeFailed, "Account closed"), (issue.Kind, issue.Error));
        Assert.Contains("new payment method", issue.Message, StringComparison.Ordinal);
        Assert.Single(_site.Ledger.Overdue, id => id == invoice.TransactionId);
        Assert.Single(await ListDebitNotesAsync(invoice));
    }

    [Fact]
    public async Task AClearedPaymentTheBankReturns_ReopensTheInvoice_Once()
    {
        // Arrange: charged and cleared.
        var invoice = await _site.IssueOverdueInvoiceAsync();
        await ChargeAsync(invoice);
        var attemptId = Assert.Single(DebitsOf(invoice));
        _site.Bank.Settle(attemptId, PaymentStatus.Succeeded);
        await ReportAsync((resolution, payment) => resolution.ClearedAsync(payment, TestContext.Current.CancellationToken), attemptId);

        // Act: returned twice, and then the first notice comes again, late.
        var first = await ReportAsync(ReturnAsync, attemptId);
        var second = await ReportAsync(ReturnAsync, attemptId);
        var late = await ReportAsync((resolution, payment) => resolution.ClearedAsync(payment, TestContext.Current.CancellationToken), attemptId);

        // Assert: owed in full again, reversed once, and nobody charges it again on their own.
        Assert.Equal((PaymentResolutionStatus.Applied, PaymentResolutionStatus.AlreadyApplied, PaymentResolutionStatus.Ignored), (first.Status, second.Status, late.Status));

        var transaction = await FindTransactionAsync(invoice);
        Assert.Equal((TransactionStatus.Outstanding, 0m, 100m), (transaction.Status, transaction.AmountPaid, transaction.OutstandingAmount));
        Assert.Single(transaction.Events, entry => entry.Type == TransactionEventType.Reversed);
        Assert.Null(transaction.AutoCharge);
        Assert.Single(_site.Ledger.Returned, id => id == invoice.TransactionId);

        var stored = await _site.InTenantAsync(services => services.GetRequiredService<IInvoiceManager>().FindByIdAsync(invoice.InvoiceId, TestContext.Current.CancellationToken).AsTask());
        Assert.Equal(InvoiceStatus.Open, stored.Status);

        var issue = Assert.Single(await ListIssuesAsync(invoice));
        Assert.Equal(PaymentIssueKinds.PaymentReturned, issue.Kind);
        Assert.Equal(100m, issue.Amount);
    }

    [Fact]
    public async Task AReturn_ReportedWhileThePaymentCannotBeCompleted_KeepsTheInvoiceOwed_AndTellsAPerson()
    {
        // Arrange: the debit cleared and the bank's notice got lost. The checkout can't be completed just now.
        var invoice = await _site.IssueOverdueInvoiceAsync();
        await ChargeAsync(invoice);
        var attemptId = Assert.Single(DebitsOf(invoice));
        _site.Bank.Settle(attemptId, PaymentStatus.Succeeded);
        _site.Unfulfillable.TransactionIds.TryAdd(invoice.TransactionId, true);

        // Act 1: the bank takes the money back, and says so twice.
        var first = await ReportAsync(ReturnAsync, attemptId);
        var second = await ReportAsync(ReturnAsync, attemptId);

        // Assert 1: a person hears of it at once, and once.
        Assert.Equal((PaymentResolutionStatus.Applied, PaymentResolutionStatus.AlreadyApplied), (first.Status, second.Status));
        Assert.Equal((PaymentIssueKinds.PaymentReturned, 100m), Assert.Single((await ListIssuesAsync(invoice)).Select(issue => (issue.Kind, issue.Amount))));

        // Act 2: the checkout could be completed now, and everything that looks after open payments runs.
        _site.Unfulfillable.TransactionIds.Clear();
        await _site.ReconcileCheckoutsAsync();
        await _site.RunTaskAsync(ChargeTask);
        await _site.ReconcileCheckoutsAsync();

        // Assert 2: the money is gone, so the invoice is owed, no receipt was sent, and nobody charges it again on their own.
        var transaction = await FindTransactionAsync(invoice);
        Assert.Equal((TransactionStatus.Outstanding, 0m, 100m), (transaction.Status, transaction.AmountPaid, transaction.OutstandingAmount));
        Assert.DoesNotContain(invoice.TransactionId, _site.Ledger.Paid);
        Assert.Single(await ListIssuesAsync(invoice));
        Assert.Single(DebitsOf(invoice));
    }

    [Fact]
    public async Task APaymentThatCannotBeCompleted_DoesNotKeepTheOnesAfterItFromBeingRecorded_NorSendsTheirReceiptsTwice()
    {
        // Arrange: three debits cleared and the bank's notices got lost. The checkout of the first can't be completed.
        var first = await _site.IssueOverdueInvoiceAsync();
        var second = await _site.IssueOverdueInvoiceAsync();
        var third = await _site.IssueOverdueInvoiceAsync();

        foreach (var invoice in new[] { first, second, third })
        {
            await ChargeAsync(invoice);
            _site.Bank.Settle(Assert.Single(DebitsOf(invoice)), PaymentStatus.Succeeded);
        }

        _site.Unfulfillable.TransactionIds.TryAdd(first.TransactionId, true);

        // Act 1
        await _site.ReconcileCheckoutsAsync();

        // Assert 1
        Assert.Equal(TransactionStatus.Outstanding, (await FindTransactionAsync(first)).Status);
        Assert.DoesNotContain(first.TransactionId, _site.Ledger.Paid);
        Assert.Equal(TransactionStatus.Paid, (await FindTransactionAsync(second)).Status);
        Assert.Equal(TransactionStatus.Paid, (await FindTransactionAsync(third)).Status);

        // Act 2: the next run, once the first can be completed.
        _site.Unfulfillable.TransactionIds.Clear();
        await _site.ReconcileCheckoutsAsync();

        // Assert 2: every payment is recorded, and told of once.
        Assert.Equal(TransactionStatus.Paid, (await FindTransactionAsync(first)).Status);
        Assert.Single(_site.Ledger.Paid, id => id == first.TransactionId);
        Assert.Single(_site.Ledger.Paid, id => id == second.TransactionId);
        Assert.Single(_site.Ledger.Paid, id => id == third.TransactionId);
    }

    private static Task<PaymentResolutionResult> ReturnAsync(IPaymentResolutionService resolution, PaymentResolutionContext payment)
    {
        payment.FailureKind = PaymentFailureKinds.Retryable;
        payment.ReasonCode = "R01";
        payment.Reason = "Insufficient funds";

        return resolution.ReturnedAsync(payment, TestContext.Current.CancellationToken);
    }

    private string[] DebitsOf(OverdueInvoice invoice)
        => [.. _site.Bank.Debits.Where(debit => debit.TransactionId == invoice.TransactionId).Select(debit => debit.AttemptId)];

    private Task<SavedPaymentMethodChargeResult> ChargeAsync(OverdueInvoice invoice)
        => _site.InTenantAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeAsync(invoice.TransactionId, TestContext.Current.CancellationToken));

    // Reports as a provider's webhook does, in a request of its own.
    private Task<PaymentResolutionResult> ReportAsync(Func<IPaymentResolutionService, PaymentResolutionContext, Task<PaymentResolutionResult>> report, string attemptId)
        => _site.InTenantAsync(services => report(services.GetRequiredService<IPaymentResolutionService>(), new PaymentResolutionContext { PaymentAttemptId = attemptId }));

    private Task<Transaction> FindTransactionAsync(OverdueInvoice invoice)
        => _site.InTenantAsync(services => services.GetRequiredService<ITransactionManager>().FindByIdAsync(invoice.TransactionId, TestContext.Current.CancellationToken).AsTask());

    private Task<PaymentIssue[]> ListIssuesAsync(OverdueInvoice invoice)
        => _site.InTenantAsync(async services => (await services.GetRequiredService<IPaymentIssueStore>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(issue => issue.ReferenceId == invoice.TransactionId)
            .ToArray());

    private Task<IReadOnlyList<Invoice>> ListDebitNotesAsync(OverdueInvoice invoice)
        => _site.InTenantAsync(services => services.GetRequiredService<ILateFeeService>().ListDebitNotesAsync(invoice.InvoiceId, TestContext.Current.CancellationToken));

    private Task<int> AssessLateFeesAsync()
        => _site.InTenantAsync(services => services.GetRequiredService<ILateFeeService>().AssessDueAsync(DateOnly.FromDateTime(DateTime.UtcNow), TestContext.Current.CancellationToken));

    // One flat fee for every overdue invoice of the site.
    private Task EnsureLateFeePolicyAsync()
        => _site.InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<ILateFeePolicyManager>();

            if ((await manager.GetAllAsync(TestContext.Current.CancellationToken)).Any())
            {
                return;
            }

            var policy = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            policy.Name = "Late fee";
            policy.Kind = LateFeeKind.Flat;
            policy.Amount = 25m;

            await manager.CreateAsync(policy, TestContext.Current.CancellationToken);
        });
}
