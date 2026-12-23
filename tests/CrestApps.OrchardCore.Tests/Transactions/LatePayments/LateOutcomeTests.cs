using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Transactions.LatePayments;

/// <summary>
/// A payment the provider accepted that clears, fails or is returned by the payer's bank days later. Each notice is
/// recorded once, in whatever order it comes, and a debt is only ever paid by money that is still there.
/// </summary>
public sealed class LateOutcomeTests
{
    [Fact]
    public async Task APaymentThatIsSettling_PaysNothingYet_AndKeepsItsSchedule()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        harness.Provider.Accepts = ChargeState.Settling;

        // Act: charged, and looked at every hour for four days.
        var charged = await harness.RunDueChargeAsync();
        await harness.PassAsync(TimeSpan.FromDays(4));

        // Assert
        Assert.Equal(SavedPaymentMethodChargeStatus.Pending, charged.ChargeStatus);
        Assert.Single(harness.Provider.Requests);
        Assert.Equal((TransactionStatus.Outstanding, 0m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Equal((LatePaymentHarness.Start, harness.Attempt.ItemId, 0), (harness.Transaction.AutoCharge.ProcessingSinceUtc, harness.Transaction.AutoCharge.ProcessingAttemptId, harness.Transaction.AutoCharge.Attempts));
        Assert.Equal(harness.Attempt, await harness.Get<IPaymentsInFlight>().FindAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken));
        Assert.Contains(LatePaymentHarness.TransactionId, (await harness.Get<IPaymentsInFlight>().ListAsync(TestContext.Current.CancellationToken)).Keys);
        Assert.Empty(harness.Issues);
    }

    [Fact]
    public async Task Cleared_RecordsThePaymentOnce()
    {
        // Arrange
        var harness = await SettleAsync();
        harness.Provider.Only.State = ChargeState.Cleared;

        // Act: the provider delivers its notice twice.
        var first = await harness.Resolution.ClearedAsync(harness.Notice(), TestContext.Current.CancellationToken);
        var second = await harness.Resolution.ClearedAsync(harness.Notice(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((PaymentResolutionStatus.Applied, PaymentResolutionStatus.AlreadyApplied), (first.Status, second.Status));
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Equal(1, harness.Count(TransactionEventType.PaymentRecorded));
        Assert.Null(harness.Transaction.AutoCharge);
        Assert.Null(await harness.Get<IPaymentsInFlight>().FindAsync(LatePaymentHarness.TransactionId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Failed_IsRetriedOnTheSameDaysAsADeclinedCard_AndThenHandedOver()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        var charged = new List<DateTime>();
        harness.Provider.Accepts = ChargeState.Settling;
        harness.Provider.WhileCharging = _ =>
        {
            charged.Add(harness.Clock.UtcNow);

            return Task.CompletedTask;
        };

        // Act: every charge fails a day after it was made.
        await harness.RunDueChargeAsync();

        foreach (var daysUntilTheRetry in new[] { 1, 3, 5, 30 })
        {
            harness.Clock.UtcNow += TimeSpan.FromDays(1);
            await FailLatestAsync(harness, PaymentFailureKinds.Retryable);
            await harness.PassAsync(TimeSpan.FromDays(daysUntilTheRetry));
        }

        // Assert: 1, 3 and 5 days after each failure, and then the payer is asked.
        var start = LatePaymentHarness.Start;
        Assert.Equal([start, start.AddDays(2), start.AddDays(6), start.AddDays(12)], charged);
        Assert.Equal(4, harness.Count(TransactionEventType.PaymentFailed));
        Assert.Null(harness.Transaction.AutoCharge);
        Assert.Equal(PaymentIssueKinds.AutoChargeFailed, Assert.Single(harness.Issues).Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APaymentChargedEarly_ThatIsNotTaken_GoesBackToTheDayItWasPlannedFor(bool daysLater)
    {
        // Arrange: staff charge a payment planned for twenty days from now.
        var planned = LatePaymentHarness.Start.AddDays(20);
        var harness = new LatePaymentHarness();
        harness.Provider.Accepts = daysLater ? ChargeState.Settling : ChargeState.Declined;
        await harness.Get<ISavedPaymentMethodChargeService>().ScheduleAsync(
            new SavedPaymentMethodChargeRequest
            {
                TransactionId = LatePaymentHarness.TransactionId,
                SavedPaymentMethodId = LatePaymentHarness.CardId,
                ChargeOnUtc = LatePaymentHarness.Start,
                PlannedUtc = planned,
            },
            TestContext.Current.CancellationToken);
        await harness.RunDueChargeAsync();

        // Act
        if (daysLater)
        {
            harness.Clock.UtcNow += TimeSpan.FromDays(3);
            await FailLatestAsync(harness, PaymentFailureKinds.Retryable);
        }

        // Assert: no retry is used up, and nothing is charged before that day.
        Assert.Equal((planned, 0), (harness.Transaction.AutoCharge.NextAttemptUtc, harness.Transaction.AutoCharge.Attempts));
        harness.Provider.Accepts = ChargeState.Cleared;
        await harness.PassAsync(planned.AddHours(-1) - harness.Clock.UtcNow);
        Assert.Single(harness.Provider.Requests);
        await harness.PassAsync(TimeSpan.FromHours(1));
        Assert.Equal(TransactionStatus.Paid, harness.Transaction.Status);
    }

    [Fact]
    public async Task APaymentChargedEarly_ThatMayNotBeRepeated_IsNotAskedForAgainOnItsDay()
    {
        // Arrange: staff charge a payment planned for twenty days from now.
        var harness = new LatePaymentHarness();
        harness.Provider.Accepts = ChargeState.Settling;
        await harness.Get<ISavedPaymentMethodChargeService>().ScheduleAsync(
            new SavedPaymentMethodChargeRequest
            {
                TransactionId = LatePaymentHarness.TransactionId,
                SavedPaymentMethodId = LatePaymentHarness.CardId,
                ChargeOnUtc = LatePaymentHarness.Start,
                PlannedUtc = LatePaymentHarness.Start.AddDays(20),
            },
            TestContext.Current.CancellationToken);
        await harness.RunDueChargeAsync();
        harness.Clock.UtcNow += TimeSpan.FromDays(3);

        // Act
        await FailLatestAsync(harness, PaymentFailureKinds.NotRepeatable);
        harness.Provider.Accepts = ChargeState.Cleared;
        await harness.PassAsync(TimeSpan.FromDays(30));

        // Assert
        Assert.Null(harness.Transaction.AutoCharge);
        Assert.Single(harness.Provider.Requests);
        Assert.DoesNotContain("new payment method", Assert.Single(harness.Issues).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failed_ReportedTwice_UsesUpOneRetry()
    {
        // Arrange
        var harness = await SettleAsync();
        Fail(harness, PaymentFailureKinds.Retryable);

        // Act
        var first = await harness.Resolution.FailedAsync(harness.Notice(), TestContext.Current.CancellationToken);
        var second = await harness.Resolution.FailedAsync(harness.Notice(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((PaymentResolutionStatus.Applied, PaymentResolutionStatus.AlreadyApplied), (first.Status, second.Status));
        Assert.Equal((1, harness.Clock.UtcNow.AddDays(1), (string)null), (harness.Transaction.AutoCharge.Attempts, harness.Transaction.AutoCharge.NextAttemptUtc, harness.Transaction.AutoCharge.ProcessingAttemptId));
        Assert.Equal(1, harness.Count(TransactionEventType.PaymentFailed));
    }

    [Theory]
    [InlineData(PaymentFailureKinds.MethodInvalid)]
    [InlineData(PaymentFailureKinds.AuthorizationRevoked)]
    public async Task Failed_WhenThePaymentMethodCannotBeChargedAgain_AsksForAnotherOneInsteadOfRetrying(string kind)
    {
        // Arrange
        var harness = await SettleAsync();
        Fail(harness, kind);

        // Act
        await harness.Resolution.FailedAsync(harness.Notice(), TestContext.Current.CancellationToken);
        await harness.PassAsync(TimeSpan.FromDays(10));

        // Assert
        Assert.Single(harness.Provider.Requests);
        Assert.Null(harness.Transaction.AutoCharge);

        var issue = Assert.Single(harness.Issues);
        Assert.Equal(PaymentIssueKinds.AutoChargeFailed, issue.Kind);
        Assert.Contains("new payment method", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failed_BecauseAPartWasPaidAnotherWay_ChargesTheRestOnTheNextRun_AndTellsNobodyOfAFailure()
    {
        // Arrange
        var harness = await SettleAsync();
        await harness.Commands.RecordOfflinePaymentAsync(LatePaymentHarness.TransactionId, 40m, "Check 12", null, TestContext.Current.CancellationToken);
        Fail(harness, PaymentFailureKinds.AmountChanged);

        // Act
        await harness.Resolution.FailedAsync(harness.Notice(), TestContext.Current.CancellationToken);
        var waiting = harness.Transaction.AutoCharge;
        var (attempts, next) = (waiting.Attempts, waiting.NextAttemptUtc);

        harness.Provider.Accepts = ChargeState.Cleared;
        await harness.PassAsync(TimeSpan.FromHours(1));

        // Assert
        Assert.Equal((0, LatePaymentHarness.Start.AddHours(1)), (attempts, next));
        Assert.Equal([100m, 60m], harness.Provider.Charges.Values.Select(charge => charge.Amount));
        Assert.Equal((TransactionStatus.Paid, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid));
        Assert.Empty(harness.Issues);
        Assert.Empty(harness.Events.DeclineReasons);
    }

    [Fact]
    public async Task Failed_BecauseAllOfItWasPaidAnotherWay_ChargesNothingMore()
    {
        // Arrange
        var harness = await SettleAsync();
        await harness.Commands.RecordOfflinePaymentAsync(LatePaymentHarness.TransactionId, 100m, "Check 12", null, TestContext.Current.CancellationToken);
        Fail(harness, PaymentFailureKinds.AmountChanged);

        // Act
        await harness.Resolution.FailedAsync(harness.Notice(), TestContext.Current.CancellationToken);
        await harness.PassAsync(TimeSpan.FromDays(10));

        // Assert
        Assert.Single(harness.Provider.Requests);
        Assert.Null(harness.Transaction.AutoCharge);
        Assert.Empty(harness.Issues);
        Assert.Empty(harness.Events.DeclineReasons);
    }

    [Fact]
    public async Task Failed_WhenItMayNotBeRepeated_AsksThePayerToPay_AndNotForAnotherPaymentMethod()
    {
        // Arrange
        var harness = await SettleAsync();
        await harness.Commands.RecordOfflinePaymentAsync(LatePaymentHarness.TransactionId, 40m, "Check 12", null, TestContext.Current.CancellationToken);
        Fail(harness, PaymentFailureKinds.NotRepeatable);

        // Act
        await harness.Resolution.FailedAsync(harness.Notice(), TestContext.Current.CancellationToken);
        await harness.PassAsync(TimeSpan.FromDays(10));

        // Assert
        Assert.Single(harness.Provider.Requests);
        Assert.Null(harness.Transaction.AutoCharge);

        var issue = Assert.Single(harness.Issues);
        Assert.Equal((PaymentIssueKinds.AutoChargeFailed, "The bank refused it."), (issue.Kind, issue.Error));
        Assert.DoesNotContain("new payment method", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeclinedCard_IsStillRetriedAfterOneThreeAndFiveDays()
    {
        // Arrange
        var harness = new LatePaymentHarness();
        var charged = new List<DateTime>();
        harness.Provider.Accepts = ChargeState.Declined;
        harness.Provider.WhileCharging = _ =>
        {
            charged.Add(harness.Clock.UtcNow);

            return Task.CompletedTask;
        };

        // Act
        await harness.RunDueChargeAsync();
        await harness.PassAsync(TimeSpan.FromDays(12));

        // Assert
        var start = LatePaymentHarness.Start;
        Assert.Equal([start, start.AddDays(1), start.AddDays(4), start.AddDays(9)], charged);
        Assert.Equal(4, harness.Provider.Requests.Distinct().Count());
        Assert.Null(harness.Transaction.AutoCharge);
        Assert.Equal(PaymentIssueKinds.AutoChargeFailed, Assert.Single(harness.Issues).Kind);
    }

    [Fact]
    public async Task Returned_TakesThePaymentBackOnce_AndTheDebtIsOwedAgain()
    {
        // Arrange
        var harness = await ClearAsync();

        // Act
        var first = await harness.Resolution.ReturnedAsync(harness.Notice(PaymentFailureKinds.Retryable, "R01", "Insufficient funds"), TestContext.Current.CancellationToken);
        var second = await harness.Resolution.ReturnedAsync(harness.Notice(PaymentFailureKinds.Retryable, "R01", "Insufficient funds"), TestContext.Current.CancellationToken);
        await harness.PassAsync(TimeSpan.FromDays(3));

        // Assert
        Assert.Equal((PaymentResolutionStatus.Applied, PaymentResolutionStatus.AlreadyApplied), (first.Status, second.Status));
        Assert.Equal((TransactionStatus.Outstanding, 0m, 100m), (harness.Transaction.Status, harness.Transaction.AmountPaid, harness.Transaction.OutstandingAmount));

        var reversal = Assert.Single(harness.Transaction.Events, entry => entry.Type == TransactionEventType.Reversed);
        Assert.Equal(("R01", harness.Attempt.ItemId, false), (reversal.Reference, reversal.PaymentAttemptId, reversal.IsAnnouncementPending));
        Assert.Contains("Insufficient funds", reversal.Message, StringComparison.Ordinal);
        Assert.Single(harness.Events.Reversed);

        var raised = Assert.Single(harness.PaymentEvents.Returned);
        Assert.Equal((100m, 0m, "R01"), (raised.Amount, raised.RefundedAmount, raised.ReasonCode));
        Assert.Equal(PaymentIssueKinds.PaymentReturned, Assert.Single(harness.Issues).Kind);

        // Nobody is charged again without a person deciding it.
        Assert.Single(harness.Provider.Requests);
        Assert.Equal(PaymentAttemptState.Returned, harness.Attempt.State);
        Assert.Equal(100m, harness.Transaction.GetReturnedPayment()?.Amount);
    }

    [Fact]
    public async Task Cleared_AfterItWasReturned_ChangesNothing()
    {
        // Arrange
        var harness = await ClearAsync();
        await harness.Resolution.ReturnedAsync(harness.Notice(), TestContext.Current.CancellationToken);

        // Act
        var cleared = await harness.Resolution.ClearedAsync(harness.Notice(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentResolutionStatus.Ignored, cleared.Status);
        Assert.Equal(100m, harness.Transaction.OutstandingAmount);
    }

    [Fact]
    public async Task Failed_AfterItCleared_IsIgnored_WhenTheProviderStillHasTheMoney()
    {
        // Arrange
        var harness = await ClearAsync();

        // Act
        var failed = await harness.Resolution.FailedAsync(harness.Notice(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentResolutionStatus.Ignored, failed.Status);
        Assert.Equal(TransactionStatus.Paid, harness.Transaction.Status);
    }

    [Fact]
    public async Task Failed_AfterItCleared_IsAReturn_WhenTheProviderSaysTheMoneyIsGone()
    {
        // Arrange
        var harness = await ClearAsync();
        Fail(harness, PaymentFailureKinds.AuthorizationRevoked);

        // Act
        var failed = await harness.Resolution.FailedAsync(harness.Notice(PaymentFailureKinds.AuthorizationRevoked, "R10", "Not authorized"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentResolutionStatus.Applied, failed.Status);
        Assert.Equal((TransactionStatus.Outstanding, 1), (harness.Transaction.Status, harness.Count(TransactionEventType.Reversed)));
    }

    [Fact]
    public async Task Returned_BeforeTheSiteHeardThatItCleared_RecordsBoth()
    {
        // Arrange: the notice that it cleared was lost.
        var harness = await SettleAsync();
        harness.Provider.Only.State = ChargeState.Cleared;

        // Act
        var returned = await harness.Resolution.ReturnedAsync(harness.Notice(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentResolutionStatus.Applied, returned.Status);
        Assert.Equal((1, 1), (harness.Count(TransactionEventType.PaymentRecorded), harness.Count(TransactionEventType.Reversed)));
        Assert.Equal((100m, 0m), (harness.Transaction.OutstandingAmount, harness.Transaction.AmountPaid));
        Assert.Null(harness.Transaction.AutoCharge);
    }

    [Fact]
    public async Task ANotice_ThatComesBeforeTheChargeCallReturned_IsRecordedOnce()
    {
        // Arrange: the provider's webhook is faster than its answer.
        var harness = new LatePaymentHarness();
        Task<PaymentResolutionResult> notice = null;
        harness.Provider.WhileCharging = context =>
        {
            notice = harness.Resolution.ClearedAsync(
                new PaymentResolutionContext { PaymentAttemptId = context.Attempt.ItemId, ProviderKey = SlowPaymentProvider.ProviderKey },
                TestContext.Current.CancellationToken);

            return Task.CompletedTask;
        };

        // Act
        await harness.RunDueChargeAsync();
        var reported = await notice;

        // Assert
        Assert.True(reported.IsHandled);
        Assert.Equal((TransactionStatus.Paid, 100m, 1), (harness.Transaction.Status, harness.Transaction.AmountPaid, harness.Count(TransactionEventType.PaymentRecorded)));
    }

    [Fact]
    public async Task ANotice_AboutAPaymentThatIsNotKnown_IsAskedForAgain()
    {
        // Arrange
        var harness = await SettleAsync();

        // Act
        var unknown = await harness.Resolution.ClearedAsync(new PaymentResolutionContext { ProviderKey = SlowPaymentProvider.ProviderKey, ProviderReference = "charge_9" }, TestContext.Current.CancellationToken);
        var another = await harness.Resolution.ClearedAsync(new PaymentResolutionContext { PaymentAttemptId = harness.Attempt.ItemId, ProviderKey = "another" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((PaymentResolutionStatus.NotFound, PaymentResolutionStatus.NotFound), (unknown.Status, another.Status));
        Assert.False(unknown.IsHandled);
    }

    [Fact]
    public async Task Returned_AfterPartOfItWasRefunded_TakesTheWholePaymentBack_AndLeavesTheRefund()
    {
        // Arrange: 30 of the 100 were given back before the bank returned all of it.
        var harness = await ClearAsync();
        await RefundAsync(harness, 30m);

        // Act
        await harness.Resolution.ReturnedAsync(harness.Notice(), TestContext.Current.CancellationToken);

        // Assert: the payer has the 30 twice, so all 100 are owed again.
        Assert.Equal((100m, 0m, 30m), (harness.Transaction.OutstandingAmount, harness.Transaction.AmountPaid, harness.Transaction.AmountRefunded));
        Assert.Equal(100m, Assert.Single(harness.Transaction.Events, entry => entry.Type == TransactionEventType.Reversed).Amount);
        Assert.Equal(1, harness.Count(TransactionEventType.Refunded));
        Assert.Equal(30m, Assert.Single(harness.PaymentEvents.Returned).RefundedAmount);
        Assert.Contains("30.00", Assert.Single(harness.Issues).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Returned_AfterAFullRefund_DoesNotReopenTheDebt()
    {
        // Arrange
        var harness = await ClearAsync();
        await RefundAsync(harness, 100m);
        harness.Transaction.Status = TransactionStatus.Refunded;

        // Act
        await harness.Resolution.ReturnedAsync(harness.Notice(), TestContext.Current.CancellationToken);

        // Assert: a person hears of it, because the payer got the money twice.
        Assert.Equal(TransactionStatus.Refunded, harness.Transaction.Status);
        Assert.Equal(PaymentIssueKinds.PaymentReturned, Assert.Single(harness.Issues).Kind);
    }

    [Fact]
    public async Task Returned_WhenAHandlerFails_ReachesTheCaller_AndIsFinishedByTheSweepWithoutASecondReversal()
    {
        // Arrange
        var harness = await ClearAsync();
        harness.PaymentEvents.Failures.Enqueue(new ConcurrencyException(new Document()));

        // Act: the provider's webhook sees the conflict, and nobody calls again but the sweep.
        await Assert.ThrowsAsync<ConcurrencyException>(() => harness.Resolution.ReturnedAsync(harness.Notice(), TestContext.Current.CancellationToken));
        var posted = await harness.Resolution.PostWaitingReturnsAsync(TestContext.Current.CancellationToken);
        var again = await harness.Resolution.PostWaitingReturnsAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((1, 0), (posted, again));
        Assert.Single(harness.PaymentEvents.Returned);
        Assert.Equal((1, 1), (harness.Count(TransactionEventType.Reversed), harness.Issues.Count));
    }

    [Fact]
    public async Task AReturnThatWaits_IsFoundBehindManyNewerOnes()
    {
        // Arrange: posting it failed, and sixty other payments were returned and posted since.
        var harness = await ClearAsync();
        harness.PaymentEvents.Failures.Enqueue(new InvalidOperationException("The accounting system is down."));
        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Resolution.ReturnedAsync(harness.Notice(), TestContext.Current.CancellationToken));

        for (var number = 0; number < 60; number++)
        {
            harness.Clock.UtcNow += TimeSpan.FromMinutes(1);

            await harness.Attempts.CreateAsync(new PaymentAttempt
            {
                ItemId = "other-" + number,
                SessionId = "other-session-" + number,
                State = PaymentAttemptState.Returned,
                ReturnPostedUtc = harness.Clock.UtcNow,
            }, TestContext.Current.CancellationToken);
        }

        // Act
        var posted = await harness.Resolution.PostWaitingReturnsAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, posted);
        Assert.Single(harness.PaymentEvents.Returned);
        Assert.Equal(1, harness.Count(TransactionEventType.Reversed));
    }

    [Fact]
    public async Task ClearedForADebtPaidAnotherWay_IsReportedToAPerson_AndNotRecordedTwice()
    {
        // Arrange: a check arrives while the bank debit is settling.
        var harness = await SettleAsync();
        await harness.Commands.RecordOfflinePaymentAsync(LatePaymentHarness.TransactionId, 100m, "Check 12", null, TestContext.Current.CancellationToken);
        harness.Provider.Only.State = ChargeState.Cleared;

        // Act
        await harness.Resolution.ClearedAsync(harness.Notice(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(100m, harness.Transaction.AmountPaid);

        var issue = Assert.Single(harness.Issues);
        Assert.Equal((PaymentIssueKinds.PaymentNotApplied, 100m), (issue.Kind, issue.Amount));
    }

    [Fact]
    public async Task APaymentThatSettlesForTooLong_IsReportedToAPersonOnce()
    {
        // Arrange
        var harness = await SettleAsync();

        // Act
        await harness.PassAsync(TimeSpan.FromDays(9));
        await harness.Resolution.CheckAsync(harness.Attempt.SessionId, TestContext.Current.CancellationToken);
        var early = harness.Issues.Count;
        await harness.PassAsync(TimeSpan.FromDays(2));
        await harness.Resolution.CheckAsync(harness.Attempt.SessionId, TestContext.Current.CancellationToken);
        await harness.Resolution.CheckAsync(harness.Attempt.SessionId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, early);
        Assert.Equal(PaymentIssueKinds.PaymentUnresolved, Assert.Single(harness.Issues).Kind);
        Assert.Single(harness.Provider.Requests);
    }

    [Fact]
    public async Task APaymentOfAProviderThatNeedsLonger_IsReportedOnlyAfterItsOwnTime()
    {
        // Arrange
        var harness = await SettleAsync();

        harness.ResolutionOptions.SettlingAfterByProvider[SlowPaymentProvider.ProviderKey] = TimeSpan.FromDays(45);

        // Act
        await harness.PassAsync(TimeSpan.FromDays(44));
        await harness.Resolution.CheckAsync(harness.Attempt.SessionId, TestContext.Current.CancellationToken);
        var early = harness.Issues.Count;
        await harness.PassAsync(TimeSpan.FromDays(2));
        await harness.Resolution.CheckAsync(harness.Attempt.SessionId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, early);
        Assert.Equal(PaymentIssueKinds.PaymentUnresolved, Assert.Single(harness.Issues).Kind);
    }

    // Charged, and settling.
    private static async Task<LatePaymentHarness> SettleAsync()
    {
        var harness = new LatePaymentHarness();
        harness.Provider.Accepts = ChargeState.Settling;
        await harness.RunDueChargeAsync();

        Assert.Equal(ChargeState.Settling, harness.Provider.Only.State);

        return harness;
    }

    private static async Task<LatePaymentHarness> ClearAsync()
    {
        var harness = await SettleAsync();
        harness.Provider.Only.State = ChargeState.Cleared;
        await harness.Resolution.ClearedAsync(harness.Notice(), TestContext.Current.CancellationToken);

        Assert.Equal(TransactionStatus.Paid, harness.Transaction.Status);

        return harness;
    }

    private static void Fail(LatePaymentHarness harness, string kind)
    {
        harness.Provider.Only.State = ChargeState.Failed;
        harness.Provider.Only.FailureKind = kind;
        harness.Provider.Only.FailureReason = "The bank refused it.";
    }

    private static async Task FailLatestAsync(LatePaymentHarness harness, string kind)
    {
        var charge = harness.Provider.Charges.Values.Last();
        charge.State = ChargeState.Failed;
        charge.FailureKind = kind;

        await harness.Resolution.FailedAsync(
            new PaymentResolutionContext { ProviderKey = SlowPaymentProvider.ProviderKey, ProviderReference = charge.Reference },
            TestContext.Current.CancellationToken);
    }

    // What the refund service and the ledger keep of a refund.
    private static async Task RefundAsync(LatePaymentHarness harness, decimal amount)
    {
        await harness.Refunds.CreateAsync(new PaymentRefund
        {
            SessionId = harness.Attempt.SessionId,
            OriginalTransactionId = harness.Attempt.TransactionId,
            RefundGrossAmount = amount,
            Currency = "USD",
            Status = RefundStatus.Succeeded,
        }, TestContext.Current.CancellationToken);

        harness.Transaction.AmountRefunded = amount;
        harness.Transaction.Events.Add(new TransactionEvent
        {
            Id = "refund-1",
            Type = TransactionEventType.Refunded,
            Amount = amount,
            PaymentAttemptId = harness.Attempt.ItemId,
            CreatedUtc = harness.Clock.UtcNow,
        });
    }
}
