using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Transactions.LatePayments;

/// <summary>
/// The site asks the payment provider for a charge and never hears back. The money may have been taken, so nothing else is
/// charged for the debt until the provider says what happened: the same charge is looked up, or repeated with the same
/// idempotency key, and when nobody can say, a person is asked.
/// </summary>
public sealed class UnansweredChargeTests
{
    [Theory]
    [InlineData(nameof(Connection.LostAfterTheCharge))]
    [InlineData(nameof(Connection.TimesOutAfterTheCharge))]
    public async Task TheRetryAfterALostAnswer_DoesNotTakeTheMoneyTwice(string connection)
    {
        // Arrange: the provider took the money, its answer was lost, and its search doesn't find the payment. The next try
        // goes the same way: a look-up that times out ends it before anything is asked for, and reaches the caller.
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Enum.Parse<Connection>(connection);
        await harness.RunDueChargeAsync();
        await Record.ExceptionAsync(() => harness.PassAsync(TimeSpan.FromHours(1)));
        harness.Provider.Connection = Connection.Works;

        // Act: the hourly task charges again.
        await harness.PassAsync(TimeSpan.FromHours(3));

        // Assert: the customer paid once, and it is recorded.
        Assert.Single(harness.Provider.Requests.Distinct());
        Assert.Equal(ChargeState.Cleared, harness.Provider.Only.State);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Equal(1, harness.Count(TransactionEventType.PaymentRecorded));
        Assert.Null(harness.Transaction.AutoCharge);
    }

    [Fact]
    public async Task AReactionThatTimesOut_DoesNotKeepTheOthersFromHearingOfADecline()
    {
        // Arrange: the first of two modules that react times out, as a request to a mail or messaging service can.
        var timingOut = new Mock<ITransactionEventHandler>();
        timingOut
            .Setup(handler => handler.AutoChargeDeclinedAsync(It.IsAny<Transaction>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException("The request timed out.", new TimeoutException()));
        var harness = new LatePaymentHarness(chargeRetryDays: [2], firstEventHandler: timingOut.Object);
        harness.Provider.Accepts = ChargeState.Declined;

        // Act
        var result = await harness.RunDueChargeAsync();

        // Assert
        Assert.Equal(SavedPaymentMethodChargeStatus.Declined, result.ChargeStatus);
        Assert.Single(harness.Events.DeclineReasons);
    }

    [Fact]
    public async Task ARequestThatNeverArrived_IsRepeatedWithTheSameKey()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostBeforeTheProvider;
        var first = await harness.RunDueChargeAsync();
        var waiting = (harness.Transaction.AutoCharge.Attempts, harness.Transaction.AutoCharge.ProcessingAttemptId);
        harness.Provider.Connection = Connection.Works;

        // Act
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert: it used up none of the card's retries, and the second request was the first one again.
        Assert.Equal(SavedPaymentMethodChargeStatus.Pending, first.ChargeStatus);
        Assert.Equal((0, harness.Attempt.ItemId), waiting);
        Assert.Equal(2, harness.Provider.Requests.Count);
        Assert.Single(harness.Provider.Requests.Distinct());
        Assert.Equal(TransactionStatus.Paid, harness.Transaction.Status);
        Assert.Equal(0, harness.Count(TransactionEventType.PaymentFailed));
    }

    [Fact]
    public async Task AnUnansweredCharge_IsRepeatedWhileChargesAreHeld()
    {
        // Arrange: it was asked for before anyone held it, and its key is only good for a day.
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();
        harness.Hold.Reason = "The customer disputes it.";
        harness.Provider.Connection = Connection.Works;

        // Act
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert: what became of it is known, and it was the same request.
        Assert.Single(harness.Provider.Requests.Distinct());
        Assert.Single(harness.Provider.Charges);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Null(harness.Transaction.AutoCharge);
    }

    [Fact]
    public async Task WhileChargesAreHeld_AnUnansweredOneThatEnds_IsNotReplaced()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostBeforeTheProvider;
        await harness.RunDueChargeAsync();
        harness.Hold.Reason = "The customer disputes it.";
        await harness.PassAsync(TimeSpan.FromHours(30));
        var asked = harness.Provider.Requests.Count;

        // Act
        var confirmed = await harness.Commands.ConfirmPaymentNotTakenAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken);
        harness.Provider.Connection = Connection.Works;
        await harness.PassAsync(TimeSpan.FromHours(50));
        var whileHeld = (harness.Provider.Requests.Count, harness.Provider.Charges.Count);
        harness.Hold.Reason = null;
        await harness.PassAsync(TimeSpan.FromHours(2));

        // Assert
        Assert.True(confirmed.Succeeded, string.Join(" ", confirmed.Errors));
        Assert.InRange(asked, 2, 24);
        Assert.Equal((asked, 0), whileHeld);
        Assert.Equal(TransactionStatus.Paid, harness.Transaction.Status);
        Assert.Single(harness.Provider.Charges);
    }

    [Fact]
    public async Task WhileChargesAreHeld_APaymentThePayerOpened_IsLeftToThem()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Hold.Reason = "The customer disputes it.";
        await harness.PayByLinkAsync();

        // Act
        await harness.PassAsync(TimeSpan.FromHours(80));

        // Assert
        Assert.Empty(harness.Provider.Closed);
        Assert.Empty(harness.Issues);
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
    public async Task NotTaken_TellsThePayerANeutralReason_AndKeepsWhoConfirmedItOnTheTransaction()
    {
        // Arrange
        var harness = new LatePaymentHarness(staffName: "Ada Staff");
        harness.Provider.Connection = Connection.LostBeforeTheProvider;
        await harness.RunDueChargeAsync();
        await harness.PassAsync(TimeSpan.FromHours(30));

        // Act
        await harness.Commands.ConfirmPaymentNotTakenAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken);

        // Assert: what notices, plans, bookings and workflows are given names nobody.
        Assert.Equal("The payment provider never answered, and no money was found to be taken.", Assert.Single(harness.Events.DeclineReasons));
        Assert.DoesNotContain("Ada", harness.Attempt.FailureReason, StringComparison.Ordinal);
        Assert.DoesNotContain("Ada", harness.Transaction.AutoCharge.LastFailure, StringComparison.Ordinal);
        Assert.All(harness.Transaction.Events, entry => Assert.DoesNotContain("Ada", entry.Message + entry.Reason, StringComparison.Ordinal));

        var note = Assert.Single(harness.Transaction.Events, entry => entry.Type == TransactionEventType.Note && entry.Message.Contains("not taken", StringComparison.Ordinal));
        Assert.Equal(("staff-1", "Ada Staff"), (note.ActorId, note.ActorName));
    }

    [Fact]
    public async Task NotTaken_WhenTheProviderKnowsBetter_RecordsThePaymentInstead()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();
        harness.Provider.SearchFinds = true;
        harness.Clock.UtcNow = LatePaymentHarness.Start.AddHours(2);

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
    public async Task AnUnansweredChargeOfTheDefault_IsRepeatedWithThePaymentMethodItWasMadeTo_WhateverTheDefaultIsNow()
    {
        // Arrange: the default is charged, the answer is lost, and the customer replaces the card before the next try.
        var harness = new LatePaymentHarness();
        harness.Transaction.AutoCharge.SavedPaymentMethodId = null;
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();
        harness.Cards.Remove(LatePaymentHarness.CardId);
        harness.DefaultCard = harness.KeepCard("card-2", "pm_2", "1881");
        harness.Provider.Connection = Connection.Works;

        // Act
        await harness.PassAsync(TimeSpan.FromHours(3));

        // Assert: the new card isn't charged for a debt the old one paid.
        Assert.Single(harness.Provider.Charges);
        Assert.Equal(["pm_1", "pm_1"], harness.Provider.PaymentMethods);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Contains("4242", harness.Transaction.AutoCollection.PaymentMethodDescription, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADefaultRemovedWhileAnotherChargeOfTheDebtIsUnanswered_IsNotReplacedByAChargeOfTheNextOne()
    {
        // Arrange: a charge by hand was never answered. The schedule knows nothing of it, and another card is the default by now.
        var harness = new LatePaymentHarness();
        harness.Transaction.AutoCharge.SavedPaymentMethodId = null;
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.Commands.ChargeSavedPaymentMethodAsync(LatePaymentHarness.TransactionId, LatePaymentHarness.CardId, TestContext.Current.CancellationToken);
        harness.Cards.Remove(LatePaymentHarness.CardId);
        harness.DefaultCard = harness.KeepCard("card-2", "pm_2", "1881");
        harness.Provider.Connection = Connection.Works;

        // Act
        var charged = await harness.RunDueChargeAsync();

        // Assert
        Assert.Equal(SavedPaymentMethodChargeStatus.Succeeded, charged.ChargeStatus);
        Assert.Single(harness.Provider.Charges);
        Assert.DoesNotContain("pm_2", harness.Provider.PaymentMethods);
        Assert.Equal(100m, harness.Transaction.AmountPaid);
        Assert.DoesNotContain("1881", harness.Transaction.AutoCollection?.PaymentMethodDescription ?? string.Empty, StringComparison.Ordinal);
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
        Assert.Equal(SavedPaymentMethodChargeStatus.Failed, charged.ChargeStatus);
        Assert.Empty(harness.Provider.Requests);
        Assert.Empty(harness.Provider.Closed);
        Assert.Equal(0, harness.Transaction.AutoCharge?.Attempts);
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATransactionWithAnUnansweredCharge_CannotBeCanceled(bool onlyWhenUnpaid)
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();

        // Act
        var canceled = onlyWhenUnpaid
            ? await harness.Commands.CancelUnpaidAsync(LatePaymentHarness.TransactionId, "No longer needed", TestContext.Current.CancellationToken)
            : await harness.Commands.CancelAsync(LatePaymentHarness.TransactionId, "No longer needed", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(canceled.Succeeded);
        Assert.Equal(TransactionStatus.Outstanding, harness.Transaction.Status);
    }

    [Fact]
    public async Task AChargeForgottenBeforeTheUpdate_IsLookedUpBeforeTheDebtIsChargedAgain()
    {
        // Arrange
        var harness = await ForgetAChargeAsync();
        harness.Provider.Connection = Connection.Works;
        harness.Provider.SearchFinds = true;

        // Act
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert
        Assert.Single(harness.Provider.Requests);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
    }

    [Fact]
    public async Task AChargeForgottenBeforeTheUpdate_WhoseLookUpTimesOut_IsNotReplaced()
    {
        // Arrange
        var harness = await ForgetAChargeAsync();
        harness.Provider.Connection = Connection.TimesOutAfterTheCharge;
        harness.Clock.UtcNow += TimeSpan.FromHours(1);

        // Act: the look-up times out, now and an hour later, whether or not the time-out reaches the caller.
        await Record.ExceptionAsync(harness.RunDueChargeAsync);
        harness.Clock.UtcNow += TimeSpan.FromHours(1);
        await Record.ExceptionAsync(harness.RunDueChargeAsync);
        var asked = harness.Provider.Requests.Count;

        harness.Provider.Connection = Connection.Works;
        harness.Provider.SearchFinds = true;
        await harness.PassAsync(TimeSpan.FromHours(2));

        // Assert: nothing was charged in the meantime, and the money the first charge took is recorded.
        Assert.Equal(1, asked);
        Assert.Single(harness.Provider.Requests);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
    }

    // Before this version, a charge whose answer was lost was recorded as canceled although the money was taken.
    private static async Task<LatePaymentHarness> ForgetAChargeAsync()
    {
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

        return harness;
    }

    [Fact]
    public async Task NotTaken_LogsWhoConfirmedIt_WhenTheNoteOnTheTransactionCannotBeSaved()
    {
        // Arrange: another command holds the transaction for too long, right after the payment was closed.
        var harness = new LatePaymentHarness(staffName: "Ada Staff");
        harness.Provider.Connection = Connection.LostBeforeTheProvider;
        await harness.RunDueChargeAsync();
        await harness.PassAsync(TimeSpan.FromHours(30));

        var refused = 0;

        harness.Lock.Acquiring = key => Task.FromResult(
            key != DefaultTransactionCommandService.LockPrefix + LatePaymentHarness.TransactionId ||
            harness.Attempt.State != PaymentAttemptState.Failed ||
            refused++ >= 2);

        // Act
        var confirmed = await harness.Commands.ConfirmPaymentNotTakenAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(confirmed.Succeeded, string.Join(" ", confirmed.Errors));
        Assert.DoesNotContain(harness.Transaction.Events, entry => entry.Type == TransactionEventType.Note && entry.ActorId == "staff-1");
        Assert.Collection(
            harness.Log.Warnings.Where(warning => warning.Contains(harness.Attempt.ItemId, StringComparison.Ordinal)),
            closing => Assert.StartsWith("User 'staff-1' is closing", closing, StringComparison.Ordinal),
            notNoted => Assert.StartsWith("User 'staff-1' closed", notNoted, StringComparison.Ordinal));
    }
}
