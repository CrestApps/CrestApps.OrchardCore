using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Tests.Transactions.LatePayments;

/// <summary>
/// A scheduled charge meets another payment of the same balance: one the payer opened in their browser and left, or an
/// earlier charge nobody can look up. The payer can't stop the charge by opening the pay link, isn't charged while they are
/// finishing, and a wait that leads nowhere ends up with a person.
/// </summary>
public sealed class BlockedChargeTests
{
    [Fact]
    public async Task APaymentThePayerLeftUnfinished_IsClosed_AndTheSavedPaymentMethodIsCharged()
    {
        // Arrange: the payer opened the pay link and left at their bank's approval page.
        var harness = new LatePaymentHarness();
        Assert.True((await harness.PayByLinkAsync()).Succeeded);
        var opened = harness.Attempt;
        await harness.RunDueChargeAsync();

        // Act
        await harness.PassAsync(TimeSpan.FromHours(2));

        // Assert: theirs was closed first, so it can't be finished any more, and the money was taken once.
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Single(harness.Provider.Requests);
        Assert.Equal([opened.ItemId], harness.Provider.Closed);
        Assert.Equal(PaymentAttemptState.Canceled, opened.State);
        Assert.False((await harness.BeginAsync(opened.SessionId)).Succeeded);
    }

    [Fact]
    public async Task APayerWhoFinishesWhileTheChargeWaits_IsNotChargedAgain()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        await harness.PayByLinkAsync();
        await harness.RunDueChargeAsync();
        harness.Provider.PayInBrowser(harness.Attempt);

        // Act
        await harness.PassAsync(TimeSpan.FromHours(3));

        // Assert
        Assert.Empty(harness.Provider.Requests);
        Assert.Empty(harness.Provider.Closed);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Null(harness.Transaction.AutoCharge);
    }

    [Fact]
    public async Task APayerWhoKeepsOpeningThePayment_StopsTheChargeForAFewHoursAtMost()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        await harness.PayByLinkAsync();
        await harness.RunDueChargeAsync();

        // Act: they open it again shortly before every try.
        for (var hour = 1; hour <= 4 && harness.Transaction.Status != TransactionStatus.Paid; hour++)
        {
            harness.Clock.UtcNow = LatePaymentHarness.Start.AddHours(hour).AddMinutes(-10);
            await harness.PayByLinkAsync();
            harness.Clock.UtcNow = LatePaymentHarness.Start.AddHours(hour);
            await harness.RunDueChargeAsync();
        }

        // Assert
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Single(harness.Provider.Requests);
        Assert.DoesNotContain(harness.AllAttempts, attempt => attempt.IsOpen());
    }

    [Fact]
    public async Task APaymentThatCannotBeClosed_IsReportedToAPersonOnce_WhoCanLetTheChargeGoOn()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.CannotClose = true;
        harness.Provider.CannotLookUp = true;
        await harness.PayByLinkAsync();
        await harness.RunDueChargeAsync();

        // Act 1: a day and a half later it still can't be checked or closed.
        await harness.PassAsync(TimeSpan.FromHours(36));

        // Assert 1: nothing was charged, and someone was told what to do.
        Assert.Empty(harness.Provider.Requests);
        Assert.Equal(TransactionStatus.Outstanding, harness.Transaction.Status);
        var issue = Assert.Single(harness.Issues);
        Assert.Equal((PaymentIssueKinds.PaymentUnresolved, LatePaymentHarness.TransactionId), (issue.Kind, issue.ReferenceId));
        Assert.Contains("Not taken", issue.Message, StringComparison.Ordinal);

        // Act 2
        var confirmed = await harness.Commands.ConfirmPaymentNotTakenAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken);
        var checkout = await harness.Get<ICheckoutSessionStore>().GetAsync(harness.Attempt.SessionId, TestContext.Current.CancellationToken);
        var checkoutStatus = checkout.Status;
        harness.Provider.CannotLookUp = false;
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert 2: the checkout of the payment a person closed ended with it, so its old page can't start another.
        Assert.Contains(checkoutStatus, new[] { CheckoutSessionStatus.Canceled, CheckoutSessionStatus.Failed });
        Assert.True(confirmed.Succeeded, string.Join(" ", confirmed.Errors));
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Single(harness.Provider.Requests);
    }

    // The payer's bank account is checked again. They allowed payments from it, so the charge waits for it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AChargeOfAPaymentMethodThatIsBeingChecked_WaitsForIt_AndIsMadeOnceAfterwards(bool isNamed)
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Transaction.AutoCharge.SavedPaymentMethodId = isNamed ? LatePaymentHarness.CardId : null;
        harness.DefaultCard.PaymentMethod.IsSuspended = true;

        // Act 1
        var first = await harness.RunDueChargeAsync();
        await harness.PassAsync(TimeSpan.FromDays(6));

        // Assert 1: no try is used up, nobody is asked to pay, and no payment was even opened.
        Assert.Equal(SavedPaymentMethodChargeStatus.Failed, first.ChargeStatus);
        Assert.Empty(harness.AllAttempts);
        Assert.Empty(harness.Provider.Requests);
        Assert.Empty(harness.Issues);
        Assert.Equal((TransactionStatus.Outstanding, 0), (harness.Transaction.Status, harness.Transaction.AutoCharge?.Attempts));
        Assert.Null(harness.Transaction.AutoCharge.WaitingSinceUtc);

        // Act 2 and assert: someone hears of a check nobody finishes, once.
        await harness.PassAsync(TimeSpan.FromDays(4));

        var issue = Assert.Single(harness.Issues);

        Assert.Equal((PaymentIssueKinds.AutoChargeFailed, LatePaymentHarness.TransactionId), (issue.Kind, issue.ReferenceId));
        Assert.Contains("being checked", issue.Message, StringComparison.Ordinal);

        // Act 3
        harness.DefaultCard.PaymentMethod.IsSuspended = false;
        await harness.PassAsync(TimeSpan.FromHours(3));

        // Assert 3
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Single(harness.Provider.Requests);
    }

    [Fact]
    public async Task ThePayer_CanPayWhileTheirPaymentMethodIsChecked_AndIsNotCutShort()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.DefaultCard.PaymentMethod.IsSuspended = true;
        await harness.RunDueChargeAsync();
        await harness.PassAsync(TimeSpan.FromDays(2));

        // Act: the charge has waited for days, but not for the payment they opened ten minutes ago.
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(50);
        await harness.PayByLinkAsync();
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(10);
        await harness.RunDueChargeAsync();

        // Assert
        Assert.Empty(harness.Provider.Closed);
        Assert.True(harness.Attempt.IsOpen());
    }

    [Theory]
    [InlineData("is processing it")]
    [InlineData("won't cancel it")]
    public async Task NotTaken_IsRefused_WhileTheProviderSaysThePaymentCanStillBeTaken(string provider)
    {
        // Arrange: the payer's payment has kept the charge waiting for over a day, so a person was asked to look at it.
        var harness = new LatePaymentHarness();
        harness.Provider.CannotClose = true;
        await harness.PayByLinkAsync();
        await harness.RunDueChargeAsync();
        await harness.PassAsync(TimeSpan.FromHours(36));
        Assert.Single(harness.Issues);

        if (provider == "is processing it")
        {
            harness.Provider.PayInBrowser(harness.Attempt);
            harness.Provider.Only.State = ChargeState.Settling;
        }

        // Act
        var confirmed = await harness.Commands.ConfirmPaymentNotTakenAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken);
        await harness.PassAsync(TimeSpan.FromHours(3));

        // Assert: it stays open, so the saved payment method isn't charged beside it.
        Assert.False(confirmed.Succeeded);
        Assert.Contains("can't be closed as not taken", Assert.Single(confirmed.Errors), StringComparison.Ordinal);
        Assert.True(harness.Attempt.IsOpen());
        Assert.Empty(harness.Provider.Requests);
    }

    [Fact]
    public async Task NotTaken_ForAChargeAnEarlierVersionForgot_RecordsThePayment_WhenTheProviderHasIt()
    {
        // Arrange: it couldn't be looked up for over a day, and now it can.
        var harness = await ForgetChargeAsync();
        harness.Provider.CannotLookUp = true;
        await harness.PassAsync(TimeSpan.FromHours(36));
        Assert.Single(harness.Issues);
        harness.Provider.CannotLookUp = false;
        harness.Provider.SearchFinds = true;

        // Act
        var confirmed = await harness.Commands.ConfirmPaymentNotTakenAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken);
        await harness.PassAsync(TimeSpan.FromHours(3));

        // Assert
        Assert.False(confirmed.Succeeded);
        Assert.Contains("was taken", Assert.Single(confirmed.Errors), StringComparison.Ordinal);
        Assert.Single(harness.Provider.Charges);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
    }

    [Fact]
    public async Task AForgottenChargeTheProviderIsStillProcessing_IsNotReplacedByAnother()
    {
        // Arrange
        var harness = await ForgetChargeAsync();
        harness.Provider.SearchFinds = true;
        harness.Provider.Only.State = ChargeState.Settling;

        // Act
        await harness.PassAsync(TimeSpan.FromHours(3));

        // Assert
        Assert.Single(harness.Provider.Requests);
        Assert.Equal(TransactionStatus.Outstanding, harness.Transaction.Status);
        Assert.Contains("is still being processed", harness.Transaction.AutoCharge.LastFailure, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NotTaken_ForAChargeAnEarlierVersionForgot_IsRefused_WhileTheProviderIsProcessingIt()
    {
        // Arrange: it couldn't be looked up for over a day, and now it can.
        var harness = await ForgetChargeAsync();
        harness.Provider.Only.State = ChargeState.Settling;
        harness.Provider.CannotLookUp = true;
        await harness.PassAsync(TimeSpan.FromHours(36));
        Assert.Single(harness.Issues);
        harness.Provider.CannotLookUp = false;
        harness.Provider.SearchFinds = true;

        // Act 1
        var confirmed = await harness.Commands.ConfirmPaymentNotTakenAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken);
        await harness.PassAsync(TimeSpan.FromHours(3));

        // Assert 1
        Assert.False(confirmed.Succeeded);
        Assert.Contains("can't be closed as not taken", Assert.Single(confirmed.Errors), StringComparison.Ordinal);
        Assert.Single(harness.Provider.Charges);

        // Act 2
        harness.Provider.Only.State = ChargeState.Cleared;
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert 2
        Assert.Single(harness.Provider.Charges);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
    }

    [Fact]
    public async Task AChargeMovedToAnotherDay_WaitsForThePayerAgainOnThatDay()
    {
        // Arrange: the payer had the pay link open when staff charged the balance early, so it goes back to its day.
        var due = LatePaymentHarness.Start.AddDays(20);
        var harness = new LatePaymentHarness();
        await harness.PayByLinkAsync();
        await harness.RunDueChargeAsync();
        Assert.NotNull(harness.Transaction.AutoCharge.WaitingSinceUtc);
        await harness.Get<ISavedPaymentMethodChargeService>().ScheduleAsync(LatePaymentHarness.TransactionId, LatePaymentHarness.CardId, due, TestContext.Current.CancellationToken);

        // Act: what they left open expires, and they open it again shortly before the charge is due.
        harness.Clock.UtcNow = due.AddDays(-1);
        await harness.SweepAsync();
        harness.Clock.UtcNow = due.AddMinutes(-10);
        await harness.PayByLinkAsync();
        var closed = harness.Provider.Closed.Count;
        harness.Clock.UtcNow = due;
        await harness.RunDueChargeAsync();

        // Assert: it isn't closed under their hands, and nobody is told that it waited for a day.
        Assert.Empty(harness.Provider.Requests);
        Assert.Equal(closed, harness.Provider.Closed.Count);
        Assert.Contains("a moment ago", harness.Transaction.AutoCharge.LastFailure, StringComparison.Ordinal);
        Assert.Equal((due, (DateTime?)null), (harness.Transaction.AutoCharge.WaitingSinceUtc, harness.Transaction.AutoCharge.WaitingReportedUtc));
        Assert.Empty(harness.Issues);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACheckoutLeftAtItsPayment_ExpiresOnceThatIsClosed_ButNotWhileMoneyMayBeOnItsWay(bool isOnItsWay)
    {
        // Arrange
        var harness = new LatePaymentHarness();

        if (isOnItsWay)
        {
            harness.Provider.Accepts = ChargeState.Settling;
            await harness.RunDueChargeAsync();
        }
        else
        {
            await harness.PayByLinkAsync();
        }

        var attempt = harness.Attempt;
        var expected = isOnItsWay ? CheckoutSessionStatus.PaymentPending : CheckoutSessionStatus.Expired;

        // Act and assert: it is left alone for as long as a checkout lives.
        harness.Clock.UtcNow = LatePaymentHarness.Start.AddHours(1);
        await harness.SweepAsync();
        Assert.True(attempt.IsOpen());

        harness.Clock.UtcNow = LatePaymentHarness.Start.AddDays(10);
        await harness.SweepAsync();
        Assert.Equal(isOnItsWay, attempt.IsOpen());
        Assert.Equal(expected, (await harness.Get<ICheckoutSessionStore>().GetAsync(attempt.SessionId, TestContext.Current.CancellationToken)).Status);
    }

    [Theory]
    [InlineData("a check of another module")]
    [InlineData("the provider, for the request itself")]
    public async Task ARepeatThatIsRefused_LeavesTheUnansweredChargeUnknown(string refusedBy)
    {
        // Arrange: the money was taken and the answer lost.
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();
        harness.Provider.Connection = Connection.Works;
        var byGate = refusedBy == "a check of another module";
        harness.Gate.Reason = byGate ? "Not now." : null;
        harness.Provider.RefusesRequests = !byGate;

        // Act 1
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert 1: a refusal that isn't about the money says nothing about the first request.
        Assert.True(harness.Attempt.IsInFlight());
        Assert.True(harness.Attempt.IsUnanswered);
        Assert.Equal(CheckoutSessionStatus.PaymentPending, (await harness.Get<ICheckoutSessionStore>().GetAsync(harness.Attempt.SessionId, TestContext.Current.CancellationToken)).Status);
        Assert.Equal(0, harness.Count(TransactionEventType.PaymentFailed));
        Assert.Equal(0, harness.Transaction.AutoCharge.Attempts);

        // Act 2
        harness.Gate.Reason = null;
        harness.Provider.RefusesRequests = false;
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert 2
        Assert.Single(harness.Provider.Charges);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
    }

    [Fact]
    public async Task ARepeatThatIsDeclined_EndsTheUnansweredCharge()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostBeforeTheProvider;
        await harness.RunDueChargeAsync();
        harness.Provider.Connection = Connection.Works;
        harness.Provider.Accepts = ChargeState.Declined;

        // Act
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert: retried a day later, as any declined card is.
        Assert.Equal(PaymentAttemptState.Failed, harness.Attempt.State);
        Assert.Equal(1, harness.Count(TransactionEventType.PaymentFailed));
        Assert.Equal((1, LatePaymentHarness.Start.AddHours(1).AddDays(1)), (harness.Transaction.AutoCharge.Attempts, harness.Transaction.AutoCharge.NextAttemptUtc));
    }

    [Fact]
    public async Task NotTaken_IsRefusedUntilTheProviderCouldShowThePayment()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();
        harness.Clock.UtcNow = LatePaymentHarness.Start.AddMinutes(90);

        // Act
        var early = await harness.Commands.ConfirmPaymentNotTakenAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(early.Succeeded);
        Assert.True(harness.Attempt.IsInFlight());

        // Act and assert: two hours after it was asked for, it can be closed.
        harness.Clock.UtcNow = LatePaymentHarness.Start.AddHours(2);
        var later = await harness.Commands.ConfirmPaymentNotTakenAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken);
        Assert.True(later.Succeeded, string.Join(" ", later.Errors));
        Assert.Equal(PaymentAttemptState.Failed, harness.Attempt.State);
    }

    [Fact]
    public async Task AnEarlierChargeThatCannotBeLookedUp_IsNotReplacedByAnother()
    {
        // Arrange: a version before this one recorded a charge whose answer was lost as canceled, and the provider's search
        // is down now.
        var harness = await ForgetChargeAsync();
        harness.Provider.CannotLookUp = true;

        // Act 1
        await harness.PassAsync(TimeSpan.FromHours(3));

        // Assert 1
        Assert.Single(harness.Provider.Requests);
        Assert.Equal(TransactionStatus.Outstanding, harness.Transaction.Status);
        Assert.Contains("couldn't be looked up", harness.Transaction.AutoCharge.LastFailure, StringComparison.Ordinal);

        // Act 2: the search works again, and finds it.
        harness.Provider.CannotLookUp = false;
        harness.Provider.SearchFinds = true;
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert 2
        Assert.Single(harness.Provider.Charges);
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
    }

    [Theory]
    [InlineData("the charge cleared")]
    [InlineData("part of it was waived")]
    public async Task APayLinkOpenedBefore_CannotPayMoreThanIsStillOwed(string meanwhile)
    {
        // Arrange
        var harness = new LatePaymentHarness();
        var opened = await harness.OpenPayLinkAsync();

        if (meanwhile == "the charge cleared")
        {
            await harness.RunDueChargeAsync();
            Assert.Equal(TransactionStatus.Paid, harness.Transaction.Status);
        }
        else
        {
            await harness.Commands.AdjustAsync(LatePaymentHarness.TransactionId, 40m, TransactionAdjustmentKind.Waiver, "Late delivery", TestContext.Current.CancellationToken);
        }

        // Act
        var begun = await harness.BeginAsync(opened);

        // Assert
        Assert.False(begun.Succeeded);
        Assert.DoesNotContain(harness.AllAttempts, attempt => attempt.SessionId == opened);
    }

    // Before this version, a charge whose answer was lost was recorded as canceled although the money was taken.
    private static async Task<LatePaymentHarness> ForgetChargeAsync()
    {
        var harness = new LatePaymentHarness();
        harness.Provider.Connection = Connection.LostAfterTheCharge;
        await harness.RunDueChargeAsync();
        harness.Provider.Connection = Connection.Works;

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
}
