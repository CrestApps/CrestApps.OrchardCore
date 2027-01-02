using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Subscriptions.PlanChanges;

/// <summary>
/// A change of plan: what the subscriber is shown is what is charged, the gateway and the agreement end up the same whatever
/// stops in between, and nothing is charged twice.
/// </summary>
public sealed class SubscriptionPlanChangeServiceTests
{
    private const string Id = PlanChangeTestContext.SubscriptionId;

    private readonly PlanChangeTestContext _context = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Offers_AreThePricesOfThePlan_WithTheOneTheSubscriberHasMarked()
    {
        var offers = await _context.Service.GetOffersAsync(_context.Subscription, Token);

        Assert.True(offers.CanChange);
        Assert.Equal(["monthly*", "monthly-plus", "monthly-light", "yearly"], offers.Offers.Select(offer => offer.PriceId + (offer.IsCurrent ? "*" : null)));
    }

    [Fact]
    public async Task Offers_RecogniseThePriceOfAnAgreementMadeBeforePricesWereRecorded()
    {
        _context.Subscription.PriceId = null;

        var offers = await _context.Service.GetOffersAsync(_context.Subscription, Token);

        Assert.Equal("monthly", Assert.Single(offers.Offers, offer => offer.IsCurrent).PriceId);
    }

    [Theory]
    [InlineData("monthly-plus", false, 60, 20, 40, 30)]
    [InlineData("yearly", false, 300, 20, 280, 376)]
    [InlineData("monthly-light", true, 0, 0, 0, 30)]
    public async Task Preview_SaysWhatIsChargedToday_AndWhenTheNextPaymentIs(string priceId, bool atPeriodEnd, decimal charge, decimal credit, decimal dueNow, int nextPaymentDay)
    {
        var quote = await _context.Service.PreviewAsync(_context.Subscription, PlanChangeTestContext.Plan, priceId, Token);

        Assert.Equal(SubscriptionPlanChangeProblem.None, quote.Problem);
        Assert.Equal((atPeriodEnd, charge, credit, dueNow), (quote.AtPeriodEnd, quote.Charge, quote.Credit, quote.DueNow));
        Assert.Equal(PlanChangeTestContext.Start.AddDays(nextPaymentDay), quote.NextBillingUtc);
        Assert.NotNull(quote.Token);
    }

    [Fact]
    public async Task Preview_ShowsWhatTheGatewaySays_AndTheChangeIsMadeForTheSameMoment()
    {
        // Arrange
        UpdateRecurringPaymentContext previewed = null;
        _context.Preview.Setup(provider => provider.Key).Returns(PlanChangeTestContext.Gateway);
        _context.Preview
            .Setup(provider => provider.PreviewUpdateAsync(It.IsAny<UpdateRecurringPaymentContext>(), It.IsAny<CancellationToken>()))
            .Callback((UpdateRecurringPaymentContext context, CancellationToken _) => previewed = context)
            .ReturnsAsync(new RecurringChangePreview { Succeeded = true, Charge = 60.01m, Credit = 19.99m, DueNow = 40.02m });

        // Act
        var quote = await _context.Service.PreviewAsync(_context.Subscription, PlanChangeTestContext.Plan, "monthly-plus", Token);
        _context.Clock.UtcNow += TimeSpan.FromMinutes(10);
        await _context.Service.ChangeAsync(Id, quote.Token, "owner-1", Token);

        // Assert
        Assert.Equal(40.02m, quote.DueNow);
        Assert.Equal(previewed.ProrationUtc, Assert.Single(_context.Asked).ProrationUtc);
    }

    [Fact]
    public async Task Preview_OfAGatewayThatDoesNotAnswer_OffersNothingToConfirm()
    {
        _context.Preview.Setup(provider => provider.Key).Returns(PlanChangeTestContext.Gateway);
        _context.Preview
            .Setup(provider => provider.PreviewUpdateAsync(It.IsAny<UpdateRecurringPaymentContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(RecurringChangePreview.Failure("No answer."));

        var quote = await _context.Service.PreviewAsync(_context.Subscription, PlanChangeTestContext.Plan, "monthly-plus", Token);

        Assert.Equal((SubscriptionPlanChangeProblem.ProviderUnavailable, null), (quote.Problem, quote.Token));
    }

    [Fact]
    public async Task ADearerPlan_IsChangedAtOnce_AndItsDifferenceIsCharged()
    {
        // Act
        var result = await _context.Service.ChangeAsync(Id, await _context.QuoteAsync("monthly-plus"), "owner-1", Token);

        // Assert
        Assert.True(result.Succeeded);
        var asked = Assert.Single(_context.Asked);
        Assert.Equal((90m, RecurringProrationBehavior.AlwaysInvoice, true, null), (asked.Amount, asked.Proration, asked.RequiresPayment, asked.FirstBillingUtc));
        Assert.Equal(("Site - Monthly plus", 90m, "monthly-plus"), (_context.Subscription.Title, _context.Subscription.Amount, _context.Subscription.PriceId));
        var change = Assert.Single(_context.Changes).PlanChanged;
        Assert.Equal(("Site - Monthly", 40m), (change.PreviousTitle, change.Change.DueNow));
    }

    [Fact]
    public async Task ACheaperPlan_WaitsForTheEndOfThePaidPeriod_AndStartsWithTheQueue()
    {
        // Act
        await _context.Service.ChangeAsync(Id, await _context.QuoteAsync("monthly-light"), "owner-1", Token);

        // Assert
        var asked = Assert.Single(_context.Asked);
        Assert.Equal((15m, RecurringProrationBehavior.None, false), (asked.Amount, asked.Proration, asked.RequiresPayment));
        Assert.Equal((30m, SubscriptionPlanChangeState.Scheduled), (_context.Subscription.Amount, _context.Subscription.PlanChange.State));
        Assert.Equal(_context.Subscription.CurrentPeriodEndUtc, _context.Queued[^1].NextAttemptUtc);
        Assert.Empty(_context.Changes);

        _context.Clock.UtcNow = _context.Subscription.CurrentPeriodEndUtc;
        await _context.Service.ContinueAsync(Id, cancellationToken: Token);

        Assert.Equal((15m, null), (_context.Subscription.Amount, _context.Subscription.PlanChange));
        Assert.Single(_context.Changes);
        Assert.Single(_context.Asked);
    }

    [Fact]
    public async Task AWaitingChange_CanBeTakenBack_AndTheGatewayBillsTheOldPriceAgain()
    {
        // Arrange
        await _context.Service.ChangeAsync(Id, await _context.QuoteAsync("monthly-light"), "owner-1", Token);
        Assert.Equal(SubscriptionPlanChangeProblem.ChangeWaiting, (await _context.Service.GetOffersAsync(_context.Subscription, Token)).Problem);

        // Act
        var result = await _context.Service.KeepCurrentPlanAsync(Id, "owner-1", Token);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Null(_context.Subscription.PlanChange);
        Assert.Equal([15m, 30m], _context.Asked.Select(asked => asked.Amount));
        Assert.NotEqual(_context.Asked[0].IdempotencyKey, _context.Asked[1].IdempotencyKey);
        Assert.True((await _context.Service.GetOffersAsync(_context.Subscription, Token)).CanChange);
    }

    [Theory]
    [InlineData("monthly-plus")]
    [InlineData("monthly-light")]
    public async Task TwoClicks_GiveOneChange(string priceId)
    {
        var token = await _context.QuoteAsync(priceId);

        Assert.True((await _context.Service.ChangeAsync(Id, token, "owner-1", Token)).Succeeded);
        Assert.True((await _context.Service.ChangeAsync(Id, token, "owner-1", Token)).Succeeded);

        Assert.Single(_context.Asked);
    }

    [Fact]
    public async Task ARefusedCard_LeavesEverythingAsItWas()
    {
        _context.Answer = () => new RecurringUpdateResult { ErrorMessage = "Your card was declined.", IsPaymentRefused = true };

        var result = await _context.Service.ChangeAsync(Id, await _context.QuoteAsync("monthly-plus"), "owner-1", Token);

        Assert.Equal(SubscriptionPlanChangeProblem.PaymentRefused, result.Problem);
        Assert.Equal((30m, null, null), (_context.Subscription.Amount, _context.Subscription.PlanChange, _context.Subscription.PlanChangedUtc));
        Assert.Empty(_context.Changes);
    }

    /// <summary>
    /// The process stopped, or the connection did, between the gateway and the agreement.
    /// </summary>
    [Fact]
    public async Task AnAnswerThatNeverCame_IsAskedForAgain_WithTheSameKey()
    {
        // Arrange
        _context.Answer = () => new RecurringUpdateResult { ErrorMessage = "Timed out.", IsUncertain = true };
        var result = await _context.Service.ChangeAsync(Id, await _context.QuoteAsync("monthly-plus"), "owner-1", Token);
        Assert.Equal(SubscriptionPlanChangeProblem.InProgress, result.Problem);
        Assert.Equal(_context.Clock.UtcNow.AddMinutes(2), Assert.Single(_context.Queued).NextAttemptUtc);
        var worker = new SubscriptionPlanChangeWorkHandler(_context.Service);

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.HandleAsync(_context.Queued[0], Token));
        _context.Answer = () => RecurringUpdateResult.Success();
        var outcome = await worker.HandleAsync(_context.Queued[0], Token);

        // Assert
        Assert.Equal(LeasedWorkOutcome.Done, outcome);
        Assert.Equal(90m, _context.Subscription.Amount);
        Assert.Single(_context.Asked.Select(asked => asked.IdempotencyKey).Distinct());
        Assert.Single(_context.Changes);
    }

    [Fact]
    public async Task TheGatewaysOwnNotice_FinishesAChangeThatStoppedHalfway()
    {
        // Arrange
        _context.Answer = () => new RecurringUpdateResult { ErrorMessage = "Timed out.", IsUncertain = true };
        await _context.Service.ChangeAsync(Id, await _context.QuoteAsync("monthly-plus"), "owner-1", Token);
        var mark = _context.Asked[0].Metadata[SubscriptionPlanBilling.ChangeMetadataKey];

        // Act
        await _context.Service.ContinueAsync(Id, "another-change", Token);
        var untouched = _context.Subscription.Amount;
        await _context.Service.ContinueAsync(Id, mark, Token);

        // Assert
        Assert.Equal((30m, 90m), (untouched, _context.Subscription.Amount));
        Assert.Single(_context.Asked);
    }

    [Fact]
    public async Task AQuote_IsGoodForHalfAnHour_ForItsOwnSubscriptionAndItsOwnAmounts()
    {
        var token = await _context.QuoteAsync("monthly-plus");

        Assert.Equal(SubscriptionPlanChangeProblem.QuoteOutdated, (await _context.Service.ChangeAsync("subscription-2", token, "owner-1", Token)).Problem);
        Assert.Equal(SubscriptionPlanChangeProblem.QuoteOutdated, (await _context.Service.ChangeAsync(Id, token + "x", "owner-1", Token)).Problem);

        _context.Subscription.Amount = 29m;
        Assert.Equal(SubscriptionPlanChangeProblem.QuoteOutdated, (await _context.Service.ChangeAsync(Id, token, "owner-1", Token)).Problem);
        _context.Subscription.Amount = 30m;

        _context.Clock.UtcNow = _context.Clock.UtcNow.AddMinutes(31);
        Assert.Equal(SubscriptionPlanChangeProblem.QuoteOutdated, (await _context.Service.ChangeAsync(Id, token, "owner-1", Token)).Problem);
        Assert.Empty(_context.Asked);
    }

    [Fact]
    public async Task ATrial_ChangesAtOnceAndForNothing()
    {
        // Arrange
        var subscription = _context.Subscription;
        subscription.Status = SubscriptionStatus.Trialing;
        subscription.CyclesBilled = 0;
        subscription.TrialEndsUtc = subscription.CurrentPeriodEndUtc;

        // Act
        var quote = await _context.Service.PreviewAsync(subscription, PlanChangeTestContext.Plan, "yearly", Token);
        await _context.Service.ChangeAsync(Id, quote.Token, "owner-1", Token);

        // Assert
        Assert.Equal((true, false, 0m, subscription.TrialEndsUtc.Value), (quote.InTrial, quote.AtPeriodEnd, quote.DueNow, quote.NextBillingUtc));
        var asked = Assert.Single(_context.Asked);
        Assert.Equal((RecurringProrationBehavior.None, subscription.TrialEndsUtc), (asked.Proration, asked.FirstBillingUtc));
        Assert.Equal((300m, DurationType.Year, SubscriptionStatus.Trialing), (_context.Subscription.Amount, _context.Subscription.DurationType, _context.Subscription.Status));
    }

    [Fact]
    public async Task WhatCannotBeChanged_SaysWhy()
    {
        await ExpectAsync(SubscriptionPlanChangeProblem.NotRunning, subscription => subscription.Status = SubscriptionStatus.PastDue);
        await ExpectAsync(SubscriptionPlanChangeProblem.Ending, subscription => subscription.CancelAtPeriodEnd = true);
        await ExpectAsync(SubscriptionPlanChangeProblem.FixedTerm, subscription => subscription.BillingCycleLimit = 12);
        await ExpectAsync(SubscriptionPlanChangeProblem.NotSupported, subscription => subscription.ProviderKey = "AnotherGateway");
        await ExpectAsync(SubscriptionPlanChangeProblem.NotSupported, subscription => subscription.ReferenceType = "Cart");
        await ExpectAsync(SubscriptionPlanChangeProblem.SeveralItems, subscription =>
        {
            subscription.Lines.Add(new SubscriptionLine());
            subscription.Lines.Add(new SubscriptionLine());
        });

        static async Task ExpectAsync(SubscriptionPlanChangeProblem problem, Action<Subscription> arrange)
        {
            var context = new PlanChangeTestContext();

            arrange(context.Subscription);

            Assert.Equal(problem, (await context.Service.GetOffersAsync(context.Subscription, Token)).Problem);
            Assert.Equal(problem, (await context.Service.PreviewAsync(context.Subscription, PlanChangeTestContext.Plan, "monthly-plus", Token)).Problem);
        }
    }

    [Fact]
    public async Task APriceThatIsGone_OrIsTheSame_IsRefused()
    {
        Assert.Equal(SubscriptionPlanChangeProblem.NotOffered, (await _context.Service.PreviewAsync(_context.Subscription, PlanChangeTestContext.Plan, "gone", Token)).Problem);
        Assert.Equal(SubscriptionPlanChangeProblem.NotOffered, (await _context.Service.PreviewAsync(_context.Subscription, "another-plan", null, Token)).Problem);
        Assert.Equal(SubscriptionPlanChangeProblem.SamePlan, (await _context.Service.PreviewAsync(_context.Subscription, PlanChangeTestContext.Plan, "monthly", Token)).Problem);

        // A plan that is no longer published is sold to nobody, and its subscribers keep it.
        var token = await _context.QuoteAsync("monthly-plus");
        _context.PlanItem = null;
        Assert.Equal(SubscriptionPlanChangeProblem.NotOffered, (await _context.Service.ChangeAsync(Id, token, "owner-1", Token)).Problem);
    }

    [Fact]
    public async Task ARule_CanRefuse_LeaveAPlanOut_AndSayWhatChanges()
    {
        // Arrange
        var rule = new Mock<ISubscriptionPlanChangeRule>();
        rule.Setup(value => value.CheckAsync(It.IsAny<Subscription>(), It.IsAny<ContentItem>(), It.IsAny<CancellationToken>())).ReturnsAsync(SubscriptionPlanChangeProblem.None);
        rule.Setup(value => value.Allows(It.IsAny<ContentItem>(), It.IsAny<ContentItem>())).Returns(true);
        rule.Setup(value => value.DescribeAsync(It.IsAny<Subscription>(), It.IsAny<ContentItem>(), It.IsAny<ContentItem>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SubscriptionPlanChangeNote(SubscriptionPlanChangeNoteKind.StopsGrowing, "People: you use 40.")]);
        _context.Rules.Add(rule.Object);

        // Act and assert
        Assert.Equal("People: you use 40.", Assert.Single((await _context.Service.PreviewAsync(_context.Subscription, PlanChangeTestContext.Plan, "monthly-light", Token)).Notes).Text);

        rule.Setup(value => value.Allows(It.IsAny<ContentItem>(), It.IsAny<ContentItem>())).Returns(false);
        Assert.Empty((await _context.Service.GetOffersAsync(_context.Subscription, Token)).Offers);

        rule.Setup(value => value.CheckAsync(It.IsAny<Subscription>(), It.IsAny<ContentItem>(), It.IsAny<CancellationToken>())).ReturnsAsync(SubscriptionPlanChangeProblem.NotReady);
        Assert.Equal(SubscriptionPlanChangeProblem.NotReady, (await _context.Service.GetOffersAsync(_context.Subscription, Token)).Problem);
    }
}
