using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Tests.Transactions.LatePayments;

/// <summary>
/// The site asks the payment provider for a charge and never hears back. The money may have been taken, so nothing else is
/// charged for the debt until the provider says what happened: the same charge is looked up, or repeated with the same
/// idempotency key, and when nobody can say, a person is asked.
/// </summary>
public sealed class UnansweredChargeTests
{
    [Fact]
    public async Task TheRetryAfterALostAnswer_DoesNotTakeTheMoneyTwice()
    {
        // Arrange: the provider took the money, its answer was lost, and its search doesn't find the payment.
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();
        harness.Provider.Connection = Connection.Works;

        // Act: the hourly task charges again.
        await harness.PassAsync(TimeSpan.FromHours(3));

        // Assert: the customer paid once, and it is recorded.
        Assert.Equal(ChargeState.Cleared, harness.Provider.Only.State);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Equal(1, harness.Count(TransactionEventType.PaymentRecorded));
        Assert.Null(harness.Transaction.AutoCharge);
    }

    [Fact]
    public async Task ARequestThatNeverArrived_IsRepeatedWithTheSameKey()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostBeforeTheProvider;
        var first = await harness.RunDueChargeAsync();
        var waiting = harness.Transaction.AutoCharge;
        harness.Provider.Connection = Connection.Works;

        // Act
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert: it used up none of the card's retries, and the second request was the first one again.
        Assert.Equal(SavedPaymentMethodChargeStatus.Pending, first.ChargeStatus);
        Assert.Equal((0, harness.Attempt.ItemId), (waiting.Attempts, waiting.ProcessingAttemptId));
        Assert.Equal(2, harness.Provider.Requests.Count);
        Assert.Single(harness.Provider.Requests.Distinct());
        Assert.Equal(TransactionStatus.Paid, harness.Transaction.Status);
        Assert.Equal(0, harness.Count(TransactionEventType.PaymentFailed));
    }

    [Fact]
    public async Task ALostAnswerTheSearchFinds_IsRecordedWithoutAskingForTheChargeAgain()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();
        harness.Provider.SearchFinds = true;

        // Act: the checkout reconciliation sweep looks the payment up.
        await harness.Resolution.CheckAsync(harness.Attempt.SessionId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(harness.Provider.Requests);
        Assert.Equal(TransactionStatus.Paid, harness.Transaction.Status);
        Assert.Null(harness.Transaction.AutoCharge);
    }

    [Fact]
    public async Task AChargeNobodyCanTellTheOutcomeOf_EndsUpWithAPerson_AndIsNeverReplaced()
    {
        // Arrange: the provider stays out of reach.
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();

        // Act: longer than the provider remembers the idempotency key, so repeating it would be a new charge.
        await harness.PassAsync(TimeSpan.FromHours(30));
        await harness.Resolution.CheckAsync(harness.Attempt.SessionId, TestContext.Current.CancellationToken);
        await harness.Resolution.CheckAsync(harness.Attempt.SessionId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(harness.Provider.Requests.Distinct());
        Assert.InRange(harness.Provider.Requests.Count, 2, 24);
        Assert.True(harness.Attempt.IsInFlight());
        Assert.NotNull(harness.Transaction.AutoCharge);

        var issue = Assert.Single(harness.Issues);
        Assert.Equal((PaymentIssueKinds.PaymentUnresolved, LatePaymentHarness.TransactionId, 100m), (issue.Kind, issue.ReferenceId, issue.Amount));
        Assert.Contains("Not taken", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NotTaken_ClosesThePayment_SoItsScheduleGoesOnWithANewCharge()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostBeforeTheProvider;
        await harness.RunDueChargeAsync();
        await harness.PassAsync(TimeSpan.FromHours(30));

        // Act
        var confirmed = await harness.Commands.ConfirmPaymentNotTakenAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken);
        var retryOn = harness.Transaction.AutoCharge?.NextAttemptUtc;
        harness.Provider.Connection = Connection.Works;
        await harness.PassAsync(TimeSpan.FromHours(25));

        // Assert: a day later, as after any charge that didn't go through.
        Assert.True(confirmed.Succeeded, string.Join(" ", confirmed.Errors));
        Assert.Equal(LatePaymentHarness.Start.AddHours(30).AddDays(1), retryOn);
        Assert.Equal(2, harness.Provider.Requests.Distinct().Count());
        Assert.Single(harness.Provider.Charges);
        Assert.Equal(TransactionStatus.Paid, harness.Transaction.Status);
    }

    [Fact]
    public async Task NotTaken_WhenTheProviderKnowsBetter_RecordsThePaymentInstead()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();
        harness.Provider.SearchFinds = true;

        // Act
        var confirmed = await harness.Commands.ConfirmPaymentNotTakenAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(confirmed.Succeeded);
        Assert.Equal(TransactionStatus.Paid, harness.Transaction.Status);
    }

    [Fact]
    public async Task AChargeMadeByHand_WhileOneIsUnanswered_RepeatsThatOne()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();
        harness.Provider.Connection = Connection.Works;

        // Act
        var charged = await harness.Commands.ChargeSavedPaymentMethodAsync(LatePaymentHarness.TransactionId, LatePaymentHarness.CardId, TestContext.Current.CancellationToken);
        await harness.PassAsync(TimeSpan.FromHours(3));

        // Assert
        Assert.Equal(SavedPaymentMethodChargeStatus.Succeeded, charged.ChargeStatus);
        Assert.Single(harness.Provider.Charges);
        Assert.Equal(1, harness.Count(TransactionEventType.PaymentRecorded));
        Assert.Null(harness.Transaction.AutoCharge);
    }

    [Fact]
    public async Task TheCustomersPayLink_IsRefusedWhileAChargeIsUnanswered()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();

        // Act
        var rejected = await Assert.ThrowsAsync<CheckoutRejectedException>(harness.OpenPayLinkAsync);

        // Assert
        Assert.Contains(rejected.Errors, error => error.Contains("still being processed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APayLinkOpenedBeforeTheCharge_CannotPayWhileTheChargeIsUnanswered()
    {
        // Arrange: the customer has the page open when the scheduled charge is made.
        var harness = new LatePaymentHarness();
        var opened = await harness.OpenPayLinkAsync();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();

        // Act
        var begun = await harness.BeginAsync(opened);

        // Assert
        Assert.False(begun.Succeeded);
        Assert.Single(harness.AllAttempts);
    }

    [Fact]
    public async Task ACustomerPayingInTheirBrowser_KeepsTheScheduledChargeWaiting()
    {
        // Arrange: the customer began to pay from the link, and hasn't finished.
        var harness = new LatePaymentHarness();
        Assert.True((await harness.PayByLinkAsync()).Succeeded);

        // Act
        var charged = await harness.RunDueChargeAsync();

        // Assert: nothing is charged behind their back, and the schedule isn't lost when they give up.
        Assert.Equal(SavedPaymentMethodChargeStatus.Pending, charged.ChargeStatus);
        Assert.Empty(harness.Provider.Requests);
        Assert.Equal(LatePaymentHarness.Start.AddHours(1), harness.Transaction.AutoCharge?.NextAttemptUtc);
    }

    [Fact]
    public async Task TwoWorkersAtOnce_ChargeOnce()
    {
        // Arrange: the provider takes a moment, so the second worker comes while the first is charging.
        var harness = new LatePaymentHarness();
        harness.Provider.WhileCharging = _ => Task.Delay(50, TestContext.Current.CancellationToken);

        // Act
        await Task.WhenAll(
            Task.Run(harness.RunDueChargeAsync, TestContext.Current.CancellationToken),
            Task.Run(harness.RunDueChargeAsync, TestContext.Current.CancellationToken));

        // Assert
        Assert.Single(harness.Provider.Requests);
        Assert.Equal(1, harness.Count(TransactionEventType.PaymentRecorded));
        Assert.Equal(100m, harness.Transaction.AmountPaid);
    }

    [Fact]
    public async Task ATransactionWithAnUnansweredCharge_CannotBeCanceled()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();

        // Act
        var canceled = await harness.Commands.CancelUnpaidAsync(LatePaymentHarness.TransactionId, "No longer needed", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(canceled.Succeeded);
        Assert.Equal(TransactionStatus.Outstanding, harness.Transaction.Status);
    }

    [Fact]
    public async Task AChargeForgottenBeforeTheUpdate_IsLookedUpBeforeTheDebtIsChargedAgain()
    {
        // Arrange: before this version, a charge whose answer was lost was recorded as canceled although the money was taken.
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();

        var attempt = harness.Attempt;
        attempt.State = PaymentAttemptState.Canceled;
        attempt.IsOffSession = false;
        attempt.IsUnanswered = false;
        attempt.FailureReason = "The charge of a saved card was not accepted.";
        (await harness.Get<ICheckoutSessionStore>().GetAsync(attempt.SessionId, TestContext.Current.CancellationToken)).Status = CheckoutSessionStatus.Canceled;
        harness.Transaction.AutoCharge = new TransactionAutoCharge
        {
            SavedPaymentMethodId = LatePaymentHarness.CardId,
            NextAttemptUtc = LatePaymentHarness.Start.AddHours(1),
        };
        harness.Provider.Connection = Connection.Works;
        harness.Provider.SearchFinds = true;

        // Act
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert
        Assert.Single(harness.Provider.Requests);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
    }
}
