using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Subscriptions.PlanChanges;

/// <summary>
/// An agreement this site invoices itself: the difference is a transaction of its own, and the next cycles are invoiced on
/// the new plan's terms.
/// </summary>
public sealed class SubscriptionPlanLedgerTests
{
    private const string Id = PlanChangeTestContext.SubscriptionId;

    private readonly PlanChangeTestContext _context = new();
    private readonly List<Transaction> _transactions = [];
    private readonly Transaction _current;

    public SubscriptionPlanLedgerTests()
    {
        var start = PlanChangeTestContext.Start;

        _current = new Transaction
        {
            ItemId = "transaction-1",
            CheckoutSessionId = "session-1",
            ObligationId = "obligation-1",
            OwnerId = "owner-1",
            Title = "Site - Monthly",
            Currency = "USD",
            Amount = 30m,
            TotalAmount = 30m,
            AmountPaid = 30m,
            Status = TransactionStatus.Paid,
            DueUtc = start.AddDays(14),
            Recurrence = new TransactionRecurrence
            {
                BillingDuration = 1,
                DurationType = DurationType.Month,
                CycleNumber = 1,
                CycleAmount = 30m,
                PeriodStartUtc = start,
                PeriodEndUtc = start.AddMonths(1),
            },
        };
        _transactions.Add(_current);

        var store = new Mock<ITransactionStore>();
        store.Setup(value => value.GetByCheckoutSessionAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(() => _transactions.ToArray());
        var manager = new Mock<ITransactionManager>();
        manager.Setup(value => value.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => new Transaction { ItemId = "transaction-2" });
        manager.Setup(value => value.CreateAsync(It.IsAny<Transaction>(), It.IsAny<CancellationToken>()))
            .Callback((Transaction transaction, CancellationToken _) => _transactions.Add(transaction));

        _context.Ledger = new SubscriptionPlanLedger(store.Object, manager.Object, _context.Clock, new PassThroughStringLocalizer<SubscriptionPlanLedger>());
        _context.Subscription.ProviderKey = "PayLater";
        _context.Subscription.BilledOffline = true;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ADearerPlan_InvoicesTheDifference_AndTheNextCyclesOnTheNewTerms()
    {
        // Act
        var token = await _context.QuoteAsync("monthly-plus");
        await _context.Service.ChangeAsync(Id, token, "owner-1", Token);
        await _context.Service.ChangeAsync(Id, token, "owner-1", Token);

        // Assert
        Assert.Empty(_context.Asked);
        Assert.Equal((90m, "Site - Monthly plus", false), (_current.Recurrence.CycleAmount, _current.Recurrence.NextTitle, _current.Recurrence.Canceled));
        var difference = Assert.Single(_transactions, transaction => transaction != _current);
        Assert.Equal((40m, 40m, TransactionStatus.Outstanding, null), (difference.Amount, difference.TotalAmount, difference.Status, difference.Recurrence));
        Assert.Equal(_context.Clock.UtcNow.AddDays(14), difference.DueUtc);
        Assert.Equal(90m, _context.Subscription.Amount);
    }

    [Fact]
    public async Task AnotherInterval_StartsANewPeriod_ThatCarriesTheScheduleOn()
    {
        await _context.Service.ChangeAsync(Id, await _context.QuoteAsync("yearly"), "owner-1", Token);

        var period = Assert.Single(_transactions, transaction => transaction != _current);
        Assert.True(_current.Recurrence.Canceled);
        Assert.Equal((280m, 300m, 2, DurationType.Year), (period.TotalAmount, period.Recurrence.CycleAmount, period.Recurrence.CycleNumber, period.Recurrence.DurationType));
        Assert.Equal(_context.Clock.UtcNow.AddYears(1), period.Recurrence.PeriodEndUtc);
        Assert.Equal(period.Recurrence.PeriodEndUtc, _context.Subscription.CurrentPeriodEndUtc);
    }

    [Fact]
    public async Task ACheaperPlan_ChangesTheNextCycle_AndTakingItBackRestoresIt()
    {
        await _context.Service.ChangeAsync(Id, await _context.QuoteAsync("monthly-light"), "owner-1", Token);
        Assert.Equal((15m, "Site - Monthly light"), (_current.Recurrence.CycleAmount, _current.Recurrence.NextTitle));
        Assert.Equal(30m, _context.Subscription.Amount);

        await _context.Service.KeepCurrentPlanAsync(Id, "owner-1", Token);
        Assert.Equal((30m, null), (_current.Recurrence.CycleAmount, _current.Recurrence.NextTitle));
        Assert.Single(_transactions);
    }

    [Fact]
    public async Task ATrial_ChangesTheFirstCycleThatIsInTheLedgerAlready()
    {
        // Arrange
        var subscription = _context.Subscription;
        var trialEnds = PlanChangeTestContext.Start.AddDays(14);
        subscription.Status = SubscriptionStatus.Trialing;
        subscription.CyclesBilled = 0;
        subscription.TrialEndsUtc = trialEnds;
        subscription.CurrentPeriodEndUtc = trialEnds;
        _current.Status = TransactionStatus.Outstanding;
        _current.AmountPaid = 0m;
        _current.Recurrence.PeriodStartUtc = trialEnds;
        _current.Recurrence.PeriodEndUtc = trialEnds.AddMonths(1);

        // Act
        await _context.Service.ChangeAsync(Id, await _context.QuoteAsync("yearly"), "owner-1", Token);

        // Assert
        Assert.Same(_current, Assert.Single(_transactions));
        Assert.Equal((300m, "Site - Yearly", trialEnds.AddYears(1)), (_current.TotalAmount, _current.Title, _current.Recurrence.PeriodEndUtc));
        Assert.Equal(trialEnds, _context.Subscription.CurrentPeriodEndUtc);
    }

    [Fact]
    public async Task WithoutTheLedger_TheSubscriptionCannotBeChangedOnline()
    {
        _context.Ledger = null;

        Assert.Equal(SubscriptionPlanChangeProblem.NotSupported, (await _context.Service.GetOffersAsync(_context.Subscription, Token)).Problem);
    }
}
