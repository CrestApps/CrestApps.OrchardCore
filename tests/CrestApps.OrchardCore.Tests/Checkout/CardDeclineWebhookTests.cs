using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Handlers;
using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Throttling;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Settings;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// SEC-C7 / RL-4 (review): with Stripe the card is confirmed in the browser against a client secret, so a decline
/// happens at Stripe and comes back only as a <c>payment_intent.payment_failed</c> webhook (or, for a subscription's first
/// payment, <c>invoice.payment_failed</c>). Neither the begin nor the reconciliation sweep sees it, and a tester could try
/// card after card against one secret with nothing counted. The webhook's failure event now counts, and after a few
/// failures, or once the network is blocked, the payment is canceled so a new begin is needed. The cancel goes through the
/// real Stripe provider against a PaymentIntent double that answers like Stripe: a succeeded intent can't be canceled.
/// </summary>
public sealed class CardDeclineWebhookTests
{
    private const string CardProvider = StripeConstants.ProcessorKey;
    private const string Network = "203.0.113.7";

    private readonly IDistributedCache _cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly InMemoryPaymentAttemptStore _attempts = new();
    private readonly InMemoryCheckoutSessionStore _sessions = new();
    private readonly List<PaymentIssue> _issues = [];
    private readonly Dictionary<string, string> _intentStatuses = new(StringComparer.Ordinal);
    private readonly List<string> _canceledIntents = [];
    private readonly List<CreateRefundRequest> _refunds = [];
    private readonly List<CancelSubscriptionRequest> _canceledSubscriptions = [];
    private readonly List<CheckoutSession> _seeded = [];
    private readonly List<string> _events = [];
    private readonly RunningFollowUps _followUps = new();

    [Fact]
    public async Task CardsDeclinedAgainstOneClientSecret_AreCounted_UntilThePaymentIsCanceled_AndTheGateRefusesTheNetwork()
    {
        var (handler, gate) = Create();
        var session = Seed("session-1");

        // Begin returned a client secret; the browser confirmed card after card and Stripe declined each.
        await SeedAttemptAsync("attempt-1", "pi_1", session);

        for (var i = 0; i < 3; i++)
        {
            await handler.PaymentFailedAsync(Failed("attempt-1", "pi_1"), TestContext.Current.CancellationToken);
        }

        var first = await _attempts.FindByIdAsync("attempt-1", TestContext.Current.CancellationToken);

        Assert.Equal(["pi_1"], _canceledIntents);
        Assert.Equal(PaymentAttemptState.Failed, first.State);

        // The client secret is dead; a new begin gets a new one, and two more declines block the network.
        await SeedAttemptAsync("attempt-2", "pi_2", session);
        await handler.PaymentFailedAsync(Failed("attempt-2", "pi_2"), TestContext.Current.CancellationToken);
        await handler.PaymentFailedAsync(Failed("attempt-2", "pi_2"), TestContext.Current.CancellationToken);

        var next = new CheckoutPaymentBeginningContext(new CheckoutFlow(Seed("session-2")), CardProvider);
        await gate.BeginningAsync(next, TestContext.Current.CancellationToken);

        Assert.True(next.IsRefused);
        Assert.Single(_issues, issue => issue.Kind == PaymentIssueKinds.SuspectedCardTesting);
    }

    [Fact]
    public async Task AFailureEventForAFinishedPayment_CountsNothing()
    {
        var (handler, _) = Create();
        var session = Seed("session-1");

        await SeedAttemptAsync("attempt-1", "pi_1", session, PaymentAttemptState.Succeeded);

        for (var i = 0; i < 6; i++)
        {
            await handler.PaymentFailedAsync(Failed("attempt-1", "pi_1"), TestContext.Current.CancellationToken);
        }

        Assert.Empty(_canceledIntents);
        Assert.Empty(_issues);
    }

    [Fact]
    public async Task ALateDeclineEvent_ForAPaymentTheBuyerPaidWithALaterCard_NeverRefundsIt()
    {
        var (handler, _) = Create();
        var session = Seed("session-1");

        // Three cards declined, then the fourth succeeded on the same PaymentIntent. The success is not processed yet, so
        // the attempt is still pending locally, and Stripe's retry of a decline event arrives now.
        await SeedAttemptAsync("attempt-1", "pi_1", session);
        await handler.PaymentFailedAsync(Failed("attempt-1", "pi_1", "evt_1"), TestContext.Current.CancellationToken);
        await handler.PaymentFailedAsync(Failed("attempt-1", "pi_1", "evt_2"), TestContext.Current.CancellationToken);
        _intentStatuses["pi_1"] = "succeeded";
        await handler.PaymentFailedAsync(Failed("attempt-1", "pi_1", "evt_3"), TestContext.Current.CancellationToken);

        var attempt = await _attempts.FindByIdAsync("attempt-1", TestContext.Current.CancellationToken);

        Assert.Empty(_refunds);
        Assert.Empty(_canceledIntents);
        Assert.Equal(PaymentAttemptState.Pending, attempt.State);
    }

    [Fact]
    public async Task ADeclineCounterThatCannotBeLocked_DoesNotCancelThePaymentAfterOneDecline()
    {
        // The attempt counter's lock can't be taken (contention, or the lock store is down); the checkout lock can.
        var (handler, _) = Create(new RefusingLock(":" + CheckoutConstants.AttemptPolicies.PaymentDeclineAttempt + ":"));
        var session = Seed("session-1");

        await SeedAttemptAsync("attempt-1", "pi_1", session);
        await handler.PaymentFailedAsync(Failed("attempt-1", "pi_1"), TestContext.Current.CancellationToken);

        var attempt = await _attempts.FindByIdAsync("attempt-1", TestContext.Current.CancellationToken);

        Assert.Empty(_canceledIntents);
        Assert.Equal(PaymentAttemptState.Pending, attempt.State);
    }

    [Fact]
    public async Task AnEventStripeDeliversAgain_CountsItsDeclineOnce()
    {
        var (handler, _) = Create();
        var session = Seed("session-1");

        await SeedAttemptAsync("attempt-1", "pi_1", session);

        // The first delivery of evt_1 counted, then a later handler threw, so the webhook answered 500 and Stripe sent it
        // again. Two declines in all: the payment stays open for a third card.
        await handler.PaymentFailedAsync(Failed("attempt-1", "pi_1", "evt_1"), TestContext.Current.CancellationToken);
        await handler.PaymentFailedAsync(Failed("attempt-1", "pi_1", "evt_1"), TestContext.Current.CancellationToken);
        await handler.PaymentFailedAsync(Failed("attempt-1", "pi_1", "evt_2"), TestContext.Current.CancellationToken);

        var attempt = await _attempts.FindByIdAsync("attempt-1", TestContext.Current.CancellationToken);

        Assert.Empty(_canceledIntents);
        Assert.Equal(PaymentAttemptState.Pending, attempt.State);
    }

    [Fact]
    public async Task CardsDeclinedOnASubscriptionsFirstInvoice_AreCounted_AndTheSubscriptionAndItsInvoiceEnd()
    {
        var (handler, _) = Create();
        var session = Seed("session-1");

        // A subscription checkout's attempt holds the subscription; Stripe reports each declined card on its first invoice
        // as invoice.payment_failed, with the subscription's metadata.
        await SeedAttemptAsync("attempt-1", "sub_1", session, obligationId: "recurring:month:1");

        for (var i = 0; i < 3; i++)
        {
            var failed = new SubscriptionPaymentFailedContext { SubscriptionId = "sub_1", TransactionId = "in_1", GatewayId = CardProvider, EventId = $"evt_{i}" };
            failed.Data[CardDeclinePaymentEventHandler.AttemptIdDataKey] = "attempt-1";

            await handler.SubscriptionPaymentFailedAsync(failed, TestContext.Current.CancellationToken);
        }

        var attempt = await _attempts.FindByIdAsync("attempt-1", TestContext.Current.CancellationToken);
        var canceled = Assert.Single(_canceledSubscriptions);

        Assert.Equal("sub_1", canceled.SubscriptionId);
        Assert.True(canceled.VoidOpenInvoice);
        Assert.Equal(PaymentAttemptState.Failed, attempt.State);
    }

    /// <summary>
    /// Round 6 review (S1): once a network was blocked, every later decline from it canceled up to 20 other live payments
    /// sharing its address, those of other buyers behind carrier-grade NAT or a company gateway included. A network block
    /// now only refuses new payments: each later decline cancels the declining payment itself, and no other.
    /// </summary>
    [Fact]
    public async Task ANetworkBlock_CancelsOnlyTheDecliningPayments_NeverOtherPayersPayments()
    {
        var (handler, _) = Create();

        // Eight buyers behind one address hold a client secret each.
        for (var i = 1; i <= 8; i++)
        {
            await SeedAttemptAsync($"attempt-{i}", $"pi_{i}", Seed($"session-{i}"));
        }

        // One card on each of the first six: the fifth decline blocks the network, and the sixth comes after the block.
        for (var i = 1; i <= 6; i++)
        {
            await handler.PaymentFailedAsync(Failed($"attempt-{i}", $"pi_{i}"), TestContext.Current.CancellationToken);
        }

        Assert.Equal(["pi_5", "pi_6"], _canceledIntents.Order(StringComparer.Ordinal));

        foreach (var pending in new[] { "attempt-1", "attempt-4", "attempt-7", "attempt-8" })
        {
            Assert.Equal(PaymentAttemptState.Pending, (await _attempts.FindByIdAsync(pending, TestContext.Current.CancellationToken)).State);
        }
    }

    [Fact]
    public async Task OnceACustomerIsBlocked_TheirOtherLivePayments_AreCanceled_FromAnyNetwork()
    {
        var (handler, _) = Create();

        // A signed-in customer pays from six networks, one checkout each, plus one more checkout still open; a renewal of
        // theirs, which no card tester started, is in progress too.
        for (var i = 1; i <= 6; i++)
        {
            await SeedAttemptAsync($"attempt-{i}", $"pi_{i}", SeedFrom($"session-{i}", $"203.0.113.{i + 10}", ownerId: "customer-1"));
        }

        await SeedAttemptAsync("attempt-renewal", "pi_renewal", SeedFrom("session-renewal", "203.0.113.30", ownerId: "customer-1"));
        (await _attempts.FindByIdAsync("attempt-renewal", TestContext.Current.CancellationToken)).IsOffSession = true;

        for (var i = 1; i <= 5; i++)
        {
            await handler.PaymentFailedAsync(Failed($"attempt-{i}", $"pi_{i}"), TestContext.Current.CancellationToken);
        }

        Assert.Equal(["pi_1", "pi_2", "pi_3", "pi_4", "pi_5", "pi_6"], _canceledIntents.Order(StringComparer.Ordinal));
        Assert.Equal(PaymentAttemptState.Failed, (await _attempts.FindByIdAsync("attempt-6", TestContext.Current.CancellationToken)).State);
        Assert.Equal(PaymentAttemptState.Pending, (await _attempts.FindByIdAsync("attempt-renewal", TestContext.Current.CancellationToken)).State);
    }

    /// <summary>
    /// Round 6 review (S1): the other payments were canceled on every decline after the block, not once. They are canceled
    /// once, by the decline that reaches the limit; a later decline cancels only its own payment.
    /// </summary>
    [Fact]
    public async Task ABlockedCustomersOtherPayments_AreCanceledOnce_ByTheDeclineThatReachesTheLimit()
    {
        var (handler, _) = Create();

        for (var i = 1; i <= 5; i++)
        {
            await SeedAttemptAsync($"attempt-{i}", $"pi_{i}", SeedFrom($"session-{i}", $"203.0.113.{i + 10}", ownerId: "customer-1"));
            await handler.PaymentFailedAsync(Failed($"attempt-{i}", $"pi_{i}"), TestContext.Current.CancellationToken);
        }

        // Two payments of the customer that were begun after the block (by a path the gate doesn't see).
        await SeedAttemptAsync("attempt-7", "pi_7", SeedFrom("session-7", "203.0.113.20", ownerId: "customer-1"));
        await SeedAttemptAsync("attempt-8", "pi_8", SeedFrom("session-8", "203.0.113.21", ownerId: "customer-1"));

        // Act: a decline after the block.
        await handler.PaymentFailedAsync(Failed("attempt-7", "pi_7"), TestContext.Current.CancellationToken);

        // Assert: the declining payment is canceled; the other is left to its own first decline.
        Assert.Contains("pi_7", _canceledIntents);
        Assert.DoesNotContain("pi_8", _canceledIntents);
        Assert.Equal(PaymentAttemptState.Pending, (await _attempts.FindByIdAsync("attempt-8", TestContext.Current.CancellationToken)).State);
    }

    /// <summary>
    /// Round 5 review: the other checkouts' payments were canceled inside the webhook, each waiting up to 10 seconds for
    /// that checkout's lock, so up to 21 locks could make the webhook time out, and every cancel was saved only when the
    /// webhook ended. They are now canceled after the webhook was answered.
    /// </summary>
    [Fact]
    public async Task TheWebhook_CancelsOnlyItsOwnPayment_AndLeavesTheOthersToAfterItAnswered()
    {
        var (handler, _) = Create();
        _followUps.RunAtOnce = false;

        for (var i = 1; i <= 6; i++)
        {
            await SeedAttemptAsync($"attempt-{i}", $"pi_{i}", SeedFrom($"session-{i}", $"203.0.113.{i + 10}", ownerId: "customer-1"));
        }

        for (var i = 1; i <= 5; i++)
        {
            await handler.PaymentFailedAsync(Failed($"attempt-{i}", $"pi_{i}"), TestContext.Current.CancellationToken);
        }

        // Answered: only the blocking decline's own payment was canceled inside the webhook.
        Assert.Equal(["pi_5"], _canceledIntents);
        Assert.Equal(PaymentAttemptState.Pending, (await _attempts.FindByIdAsync("attempt-6", TestContext.Current.CancellationToken)).State);

        // After the answer, the others go.
        await _followUps.RunPendingAsync();

        Assert.Equal(["pi_1", "pi_2", "pi_3", "pi_4", "pi_5", "pi_6"], _canceledIntents.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task EachOtherCheckout_IsCommittedWhileItsLockIsHeld_AndABusyOneIsSkippedAfterAShortWait()
    {
        // Arrange: session-3's lock is held by something else.
        var locks = new RecordingLock(_events, busyFragment: "session-3");
        var (handler, _) = Create(locks);

        for (var i = 1; i <= 6; i++)
        {
            await SeedAttemptAsync($"attempt-{i}", $"pi_{i}", SeedFrom($"session-{i}", $"203.0.113.{i + 10}", ownerId: "customer-1"));
        }

        // Act: the fifth decline blocks the customer.
        for (var i = 1; i <= 5; i++)
        {
            await handler.PaymentFailedAsync(Failed($"attempt-{i}", $"pi_{i}"), TestContext.Current.CancellationToken);
        }

        // Assert: the busy checkout keeps its payment, for its own next decline or the sweep.
        Assert.Equal(PaymentAttemptState.Pending, (await _attempts.FindByIdAsync("attempt-3", TestContext.Current.CancellationToken)).State);
        Assert.Equal(PaymentAttemptState.Failed, (await _attempts.FindByIdAsync("attempt-6", TestContext.Current.CancellationToken)).State);
        Assert.DoesNotContain("pi_3", _canceledIntents);

        // No other checkout's lock is waited on for long.
        Assert.All(locks.SessionLockTimeouts.Where(entry => !entry.Key.EndsWith("session-5", StringComparison.Ordinal)), entry => Assert.True(entry.Value <= BlockedPaymentCanceler.LockTimeout, entry.Key));

        // Each canceled checkout is saved before its lock is released.
        foreach (var sessionId in new[] { "session-1", "session-2", "session-4", "session-6" })
        {
            var acquired = _events.IndexOf("lock " + sessionId);
            var released = _events.IndexOf("release " + sessionId);

            Assert.True(acquired >= 0 && released > acquired, sessionId);
            Assert.Contains(_events.Skip(acquired).Take(released - acquired), entry => entry == "save");
        }
    }

    /// <summary>
    /// Round 6 review (S1): once an agent platform was blocked, its other buyers' live payments were canceled, so one buyer
    /// on a public agent could cancel every other buyer's payment. A platform block now only refuses new payments.
    /// </summary>
    [Fact]
    public async Task AnAgentPlatformBlock_NeverCancelsItsOtherBuyersPayments()
    {
        var (handler, gate) = Create(platformLimit: 5);

        // Six buyers of one platform hold a client secret each.
        for (var i = 1; i <= 6; i++)
        {
            await SeedAttemptAsync($"attempt-{i}", $"pi_{i}", SeedKey($"session-{i}", ClientNetworkKey.ForAgentBuyer("platform-1", "chk-" + i)));
        }

        // One card on each of the first five buyers: the fifth decline blocks the platform, not any one buyer.
        for (var i = 1; i <= 5; i++)
        {
            await handler.PaymentFailedAsync(Failed($"attempt-{i}", $"pi_{i}"), TestContext.Current.CancellationToken);
        }

        var next = new CheckoutPaymentBeginningContext(new CheckoutFlow(SeedKey("session-next", ClientNetworkKey.ForAgentBuyer("platform-1", "chk-new"))), CardProvider);
        await gate.BeginningAsync(next, TestContext.Current.CancellationToken);

        Assert.True(next.IsRefused);
        Assert.Equal(["pi_5"], _canceledIntents);
        Assert.Equal(PaymentAttemptState.Pending, (await _attempts.FindByIdAsync("attempt-6", TestContext.Current.CancellationToken)).State);
    }

    /// <summary>
    /// Round 6 review (S1): an agent buyer's key names one buyer, so once that buyer is blocked their other live payments,
    /// such as a new store checkout of the same agent checkout, are canceled; another buyer of the platform's are not.
    /// </summary>
    [Fact]
    public async Task OnceAnAgentBuyerIsBlocked_TheirOtherLivePayments_AreCanceled_AndNoOtherBuyers()
    {
        var (handler, _) = Create();
        var buyer = ClientNetworkKey.ForAgentBuyer("platform-1", "chk-1");

        await SeedAttemptAsync("attempt-1", "pi_1", SeedKey("session-1", buyer));
        await SeedAttemptAsync("attempt-2", "pi_2", SeedKey("session-2", buyer));
        await SeedAttemptAsync("attempt-3", "pi_3", SeedKey("session-3", buyer));
        await SeedAttemptAsync("attempt-other", "pi_other", SeedKey("session-other", ClientNetworkKey.ForAgentBuyer("platform-1", "chk-2")));

        // Three cards on the first payment (which cancels it) and two on the second: the fifth decline blocks the buyer.
        for (var i = 0; i < 3; i++)
        {
            await handler.PaymentFailedAsync(Failed("attempt-1", "pi_1"), TestContext.Current.CancellationToken);
        }

        await handler.PaymentFailedAsync(Failed("attempt-2", "pi_2"), TestContext.Current.CancellationToken);
        await handler.PaymentFailedAsync(Failed("attempt-2", "pi_2"), TestContext.Current.CancellationToken);

        Assert.Equal(PaymentAttemptState.Failed, (await _attempts.FindByIdAsync("attempt-3", TestContext.Current.CancellationToken)).State);
        Assert.Contains("pi_3", _canceledIntents);
        Assert.Equal(PaymentAttemptState.Pending, (await _attempts.FindByIdAsync("attempt-other", TestContext.Current.CancellationToken)).State);
    }

    /// <summary>
    /// RL-2 owner decision (b): a checkout begun through a private proxy that no one applied shares its network key with
    /// every buyer of the store, so its declines neither block the network nor cancel the other buyers' payments.
    /// </summary>
    [Fact]
    public async Task DeclinesThroughASharedProxy_DoNotBlockTheNetwork_NorCancelOtherBuyersPayments()
    {
        var (handler, gate) = Create();

        for (var i = 1; i <= 6; i++)
        {
            await SeedAttemptAsync($"attempt-{i}", $"pi_{i}", SeedFrom($"session-{i}", "10.0.0.2", networkIsProxy: true));
            await handler.PaymentFailedAsync(Failed($"attempt-{i}", $"pi_{i}"), TestContext.Current.CancellationToken);
        }

        var next = new CheckoutPaymentBeginningContext(new CheckoutFlow(SeedFrom("session-next", "10.0.0.2", networkIsProxy: true)), CardProvider);
        await gate.BeginningAsync(next, TestContext.Current.CancellationToken);

        Assert.Empty(_canceledIntents);
        Assert.False(next.IsRefused);
        Assert.DoesNotContain(_issues, issue => issue.Kind == PaymentIssueKinds.SuspectedCardTesting);
    }

    /// <summary>
    /// M1 (final review): a payment set aside when the total changed kept its client secret at Stripe, and each decline
    /// against it named a superseded attempt, so nothing was counted and the payment was never canceled. A decline that
    /// names a superseded attempt and its own PaymentIntent now counts, and cancels the payment while it is unpaid.
    /// </summary>
    [Fact]
    public async Task DeclinesAgainstASupersededPayment_AreCounted_AndItsClientSecretIsCanceled()
    {
        var (handler, gate) = Create();

        for (var i = 1; i <= 5; i++)
        {
            await SeedAttemptAsync($"attempt-{i}", $"pi_{i}", Seed($"session-{i}"), PaymentAttemptState.Canceled, isSuperseded: true);
            await handler.PaymentFailedAsync(Failed($"attempt-{i}", $"pi_{i}"), TestContext.Current.CancellationToken);
        }

        Assert.Equal(["pi_1", "pi_2", "pi_3", "pi_4", "pi_5"], _canceledIntents);
        Assert.True((await _attempts.FindByIdAsync("attempt-1", TestContext.Current.CancellationToken)).IsSuperseded);

        var next = new CheckoutPaymentBeginningContext(new CheckoutFlow(Seed("session-next")), CardProvider);
        await gate.BeginningAsync(next, TestContext.Current.CancellationToken);

        Assert.True(next.IsRefused);
    }

    [Fact]
    public async Task ADeclineNamingASupersededAttempt_ForAnotherPaymentIntent_CountsNothing()
    {
        var (handler, _) = Create();

        await SeedAttemptAsync("attempt-1", "pi_1", Seed("session-1"), PaymentAttemptState.Canceled, isSuperseded: true);
        _intentStatuses["pi_other"] = "requires_payment_method";

        for (var i = 0; i < 6; i++)
        {
            await handler.PaymentFailedAsync(Failed("attempt-1", "pi_other"), TestContext.Current.CancellationToken);
        }

        Assert.Empty(_canceledIntents);
        Assert.Empty(_issues);
    }

    /// <summary>
    /// Round 4: a staff charge or an installment autopay on a saved card has no card tester behind it. Its declines, which
    /// come back by webhook, never raise the card-testing counters, whether its attempt says so or only the event's metadata.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeclinesOfAnOffSessionCharge_AreNotCountedAgainstThePayer(bool flaggedOnTheAttempt)
    {
        var (handler, gate) = Create();
        var session = Seed("session-1");

        foreach (var (attemptId, intentId) in new[] { ("attempt-1", "pi_1"), ("attempt-2", "pi_2") })
        {
            await SeedAttemptAsync(attemptId, intentId, session);
            (await _attempts.FindByIdAsync(attemptId, TestContext.Current.CancellationToken)).IsOffSession = flaggedOnTheAttempt;

            for (var i = 0; i < 3; i++)
            {
                var failed = Failed(attemptId, intentId);

                if (!flaggedOnTheAttempt)
                {
                    failed.Data[CardDeclinePaymentEventHandler.OffSessionDataKey] = "true";
                }

                await handler.PaymentFailedAsync(failed, TestContext.Current.CancellationToken);
            }
        }

        var next = new CheckoutPaymentBeginningContext(new CheckoutFlow(Seed("session-2")), CardProvider);
        await gate.BeginningAsync(next, TestContext.Current.CancellationToken);

        Assert.False(next.IsRefused);
        Assert.Empty(_issues);
    }

    /// <summary>
    /// Round 4: a decline whose network counter couldn't be locked was taken for one from a network already blocked, so it
    /// was counted for the store neither. Only a real block keeps a decline off the store's count.
    /// </summary>
    [Fact]
    public async Task ADeclineWhoseNetworkCounterCannotBeLocked_StillCountsForTheStore()
    {
        var (handler, _) = Create(new RefusingLock(":" + CheckoutConstants.AttemptPolicies.PaymentDeclineNetwork + ":"));
        var session = Seed("session-1");

        await SeedAttemptAsync("attempt-1", "pi_1", session);
        await handler.PaymentFailedAsync(Failed("attempt-1", "pi_1"), TestContext.Current.CancellationToken);

        var store = await CreatePeekingLimiter().PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineStore, PaymentDeclineRecorder.StoreKey, TestContext.Current.CancellationToken);

        Assert.Equal(29, store.Remaining);
    }

    /// <summary>
    /// Round 4 (left from round 3): one holder of an IPv6 /48 has 65,536 /64 networks, and the decline block was keyed on
    /// the /64 alone, so rotating networks gave a fresh decline budget with each. Declines now count for the /48 too.
    /// </summary>
    [Fact]
    public async Task DeclinesFromManyNetworksOfOneIPv6Site_BlockTheSite()
    {
        var (handler, gate) = Create();

        for (var network = 1; network <= 5; network++)
        {
            var session = SeedFrom("session-" + network, $"2001:db8:1:{network}::7");
            var attemptId = "attempt-" + network;
            var intentId = "pi_" + network;

            await SeedAttemptAsync(attemptId, intentId, session);

            for (var i = 0; i < 3; i++)
            {
                await handler.PaymentFailedAsync(Failed(attemptId, intentId), TestContext.Current.CancellationToken);
            }
        }

        var next = new CheckoutPaymentBeginningContext(new CheckoutFlow(SeedFrom("session-next", "2001:db8:1:99::7")), CardProvider);
        await gate.BeginningAsync(next, TestContext.Current.CancellationToken);

        var elsewhere = new CheckoutPaymentBeginningContext(new CheckoutFlow(SeedFrom("session-elsewhere", "2001:db8:2:1::7")), CardProvider);
        await gate.BeginningAsync(elsewhere, TestContext.Current.CancellationToken);

        Assert.True(next.IsRefused);
        Assert.False(elsewhere.IsRefused);
        Assert.Contains(_issues, issue => issue.Kind == PaymentIssueKinds.SuspectedCardTesting && issue.Error.StartsWith("IPv6 site 2001:db8:1::/48", StringComparison.Ordinal));
    }

    private CheckoutSession SeedFrom(string sessionId, string address, string ownerId = null, bool networkIsProxy = false)
    {
        var session = new CheckoutSession { SessionId = sessionId, OwnerId = ownerId, Status = CheckoutSessionStatus.AwaitingProvider, Currency = "USD" };
        session.Put(new CheckoutClientInfo { NetworkKey = ClientNetworkKey.FromAddress(address), NetworkIsProxy = networkIsProxy });
        _sessions.Seed(session);
        _seeded.Add(session);

        return session;
    }

    // A limiter over the same cache and policies, to read a counter the handler kept.
    private DistributedAttemptLimiter CreatePeekingLimiter()
        => new(_cache, new LocalLock(NullLogger<LocalLock>.Instance), new ShellSettings { Name = "Default" }, new TestClock(DateTime.UtcNow), Options.Create(CreateOptions()), NullLogger<DistributedAttemptLimiter>.Instance);

    private static PaymentFailedContext Failed(string attemptId, string intentId, string eventId = null)
    {
        var context = new PaymentFailedContext { TransactionId = intentId, GatewayId = CardProvider, FailureCode = "card_declined", EventId = eventId ?? Guid.NewGuid().ToString("n") };
        context.Data[CardDeclinePaymentEventHandler.AttemptIdDataKey] = attemptId;

        return context;
    }

    private CheckoutSession Seed(string sessionId)
        => SeedFrom(sessionId, Network);

    // A checkout whose payment was begun with a key that isn't an address, such as an agent buyer's.
    private CheckoutSession SeedKey(string sessionId, string clientKey)
    {
        var session = new CheckoutSession { SessionId = sessionId, Status = CheckoutSessionStatus.AwaitingProvider, Currency = "USD" };
        session.Put(new CheckoutClientInfo { NetworkKey = clientKey });
        _sessions.Seed(session);
        _seeded.Add(session);

        return session;
    }

    private Task SeedAttemptAsync(string attemptId, string reference, CheckoutSession session, PaymentAttemptState state = PaymentAttemptState.Pending, string obligationId = CheckoutObligations.OneTime, bool isSuperseded = false)
    {
        // After a decline Stripe leaves the PaymentIntent waiting for another card.
        _intentStatuses[reference] = "requires_payment_method";

        return _attempts.CreateAsync(new PaymentAttempt
        {
            ItemId = attemptId,
            SessionId = session.SessionId,
            ProviderKey = CardProvider,
            ObligationId = obligationId,
            ProviderReference = reference,
            ExpectedAmount = 30m,
            Currency = "USD",
            State = state,
            IsSuperseded = isSuperseded,
        }).AsTask();
    }

    private (IPaymentEvent Handler, PaymentVelocityGate Gate) Create(IDistributedLock distributedLock = null, int platformLimit = 50)
    {
        distributedLock ??= new LocalLock(NullLogger<LocalLock>.Instance);

        var options = CreateOptions();
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineAgentPlatform, platformLimit, TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30));

        var clock = new TestClock(DateTime.UtcNow);
        var limiter = new DistributedAttemptLimiter(_cache, distributedLock, new ShellSettings { Name = "Default" }, clock, Options.Create(options), NullLogger<DistributedAttemptLimiter>.Instance);

        var resolver = new Mock<ICheckoutPaymentProviderResolver>();
        resolver.Setup(r => r.GetProvider(CardProvider)).Returns(CreateStripeProvider(clock));

        var issues = new Mock<IPaymentIssueRecorder>();
        issues.Setup(i => i.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentIssue, CancellationToken>((issue, _) => _issues.Add(issue))
            .ReturnsAsync(true);

        var site = new Mock<ISite>();
        site.Setup(s => s.GetOrCreate<PaymentProtectionSettings>()).Returns(new PaymentProtectionSettings());
        var siteService = new Mock<ISiteService>();
        siteService.Setup(s => s.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var services = new ServiceCollection()
            .AddSingleton<IAttemptLimiter>(limiter)
            .AddSingleton(resolver.Object)
            .AddSingleton(issues.Object)
            .AddSingleton(Options.Create(options))
            .AddSingleton<IPaymentAttemptStore>(_attempts)
            .AddSingleton<ICheckoutSessionStore>(_sessions)
            .AddSingleton(distributedLock)
            .AddSingleton(siteService.Object)
            .AddSingleton(CreateYesSqlSession())
            .AddSingleton<IPaymentFollowUpScheduler>(_followUps)
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<BlockedPaymentCanceler>(provider))
            .AddSingleton<IPaymentDeclineBlockHandler>(provider => ActivatorUtilities.CreateInstance<BlockedPayerPaymentsBlockHandler>(provider))
            .AddSingleton<IStringLocalizer<PaymentVelocityGate>>(new PassThroughStringLocalizer<PaymentVelocityGate>())
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddSingleton<IPaymentDeclineRecorder>(provider => ActivatorUtilities.CreateInstance<PaymentDeclineRecorder>(provider))
            .AddSingleton<ILiveCheckoutLookup>(new SeededLiveCheckoutLookup(_seeded))
            .BuildServiceProvider();

        _followUps.Services = services;

        return (ActivatorUtilities.CreateInstance<CardDeclinePaymentEventHandler>(services), ActivatorUtilities.CreateInstance<PaymentVelocityGate>(services));
    }

    private static AttemptLimitOptions CreateOptions()
    {
        var options = new AttemptLimitOptions();
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginProxy, 120, TimeSpan.FromMinutes(10));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginCheckout, 8, TimeSpan.FromHours(24));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineNetwork, 5, TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineSite, 15, TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineCustomer, 5, TimeSpan.FromHours(1), TimeSpan.FromHours(1));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineStore, 30, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineAttempt, 3, TimeSpan.FromHours(24), TimeSpan.FromHours(24));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineEvent, 1, TimeSpan.FromDays(3));

        return options;
    }

    // The real Stripe provider over doubles that answer as Stripe does: a PaymentIntent can be canceled in any state but
    // succeeded or canceled, and a refund is recorded so a test can see one was asked for.
    private StripeCheckoutPaymentProvider CreateStripeProvider(TestClock clock)
    {
        var intents = new Mock<IStripePaymentIntentService>();
        intents.Setup(service => service.RetrieveAsync(It.IsAny<RetrievePaymentIntentRequest>()))
            .ReturnsAsync((RetrievePaymentIntentRequest request) => new PaymentIntentDetails
            {
                Id = request.PaymentIntentId,
                Status = _intentStatuses[request.PaymentIntentId],
                Amount = 3000,
                AmountReceived = _intentStatuses[request.PaymentIntentId] == "succeeded" ? 3000 : 0,
                Currency = "usd",
            });
        intents.Setup(service => service.CancelAsync(It.IsAny<CancelPaymentIntentRequest>()))
            .ReturnsAsync((CancelPaymentIntentRequest request) =>
            {
                if (_intentStatuses[request.PaymentIntentId] is "succeeded" or "canceled")
                {
                    throw new InvalidOperationException($"You cannot cancel this PaymentIntent because it has a status of {_intentStatuses[request.PaymentIntentId]}.");
                }

                _intentStatuses[request.PaymentIntentId] = "canceled";
                _canceledIntents.Add(request.PaymentIntentId);

                return new PaymentIntentDetails { Id = request.PaymentIntentId, Status = "canceled" };
            });

        var refunds = new Mock<IStripeRefundService>();
        refunds.Setup(service => service.CreateAsync(It.IsAny<CreateRefundRequest>()))
            .ReturnsAsync((CreateRefundRequest request) =>
            {
                _refunds.Add(request);

                return new RefundDetails { Id = "re_1", Status = "succeeded", Amount = 3000, Currency = "usd" };
            });

        var subscriptions = new Mock<IStripeSubscriptionService>();
        subscriptions.Setup(service => service.GetAsync(It.IsAny<string>()))
            .ReturnsAsync((string id) => new SubscriptionDetails { Id = id, Status = _intentStatuses[id] == "canceled" ? "canceled" : "incomplete" });
        subscriptions.Setup(service => service.CancelAsync(It.IsAny<CancelSubscriptionRequest>()))
            .ReturnsAsync((CancelSubscriptionRequest request) =>
            {
                _intentStatuses[request.SubscriptionId] = "canceled";
                _canceledSubscriptions.Add(request);

                return new SubscriptionDetails { Id = request.SubscriptionId, Status = "canceled" };
            });

        return new StripeCheckoutPaymentProvider(
            intents.Object,
            Mock.Of<IStripePaymentMethodService>(),
            subscriptions.Object,
            refunds.Object,
            Mock.Of<IStripeCheckoutCustomerResolver>(),
            Mock.Of<IStripeWalletService>(),
            new InMemoryPaymentRefundStore(),
            clock,
            NullLogger<StripeCheckoutPaymentProvider>.Instance,
            new PassThroughStringLocalizer<StripeCheckoutPaymentProvider>());
    }

    // Answers as LiveCheckoutLookup does over CheckoutSessionIndex (LiveCheckoutLookupTests runs the real query): the live
    // checkouts whose indexed network hash or owner matches, the network hash being empty for a shared proxy.
    private sealed class SeededLiveCheckoutLookup : ILiveCheckoutLookup
    {
        private readonly List<CheckoutSession> _sessions;

        public SeededLiveCheckoutLookup(List<CheckoutSession> sessions)
            => _sessions = sessions;

        public Task<IReadOnlyList<string>> ListLiveSessionIdsAsync(string networkKey, string ownerId, int limit, CancellationToken cancellationToken = default)
        {
            var hash = CheckoutSessionIndexProvider.HashNetwork(networkKey);

            IReadOnlyList<string> ids = [.. _sessions
                .Where(session => session.Status is CheckoutSessionStatus.Pending or CheckoutSessionStatus.AwaitingProvider or CheckoutSessionStatus.PaymentPending)
                .Where(session =>
                {
                    var indexed = session.TryGet<CheckoutClientInfo>(out var client) && !client.NetworkIsProxy ? CheckoutSessionIndexProvider.HashNetwork(client.NetworkKey) : null;

                    return (hash is not null && string.Equals(indexed, hash, StringComparison.Ordinal)) ||
                        (!string.IsNullOrEmpty(ownerId) && string.Equals(session.OwnerId, ownerId, StringComparison.Ordinal));
                })
                .Select(session => session.SessionId)
                .Take(limit)];

            return Task.FromResult(ids);
        }

        public Task<IReadOnlyCollection<string>> ListEndedSessionIdsAsync(IEnumerable<string> sessionIds, CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<string> ids = [.. _sessions
                .Where(session => session.Status is CheckoutSessionStatus.Failed or CheckoutSessionStatus.Canceled or CheckoutSessionStatus.Expired)
                .Select(session => session.SessionId)
                .Intersect(sessionIds, StringComparer.Ordinal)];

            return Task.FromResult(ids);
        }

        public Task<bool> MayStillTakeMoneyAsync(CheckoutPaymentHold hold, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("The card-testing protection asks for no hold.");

        public Task<string> FindOwnerIdAsync(string sessionId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    // A YesSql session whose commits are recorded among the lock events.
    private global::YesSql.ISession CreateYesSqlSession()
    {
        var session = new Mock<global::YesSql.ISession>();
        session.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>())).Callback(() => _events.Add("save")).Returns(Task.CompletedTask);

        return session.Object;
    }

    // Runs follow-up work at once with the test's services, as if the webhook had been answered, or keeps it for later.
    private sealed class RunningFollowUps : IPaymentFollowUpScheduler
    {
        private readonly List<Func<IServiceProvider, Task>> _pending = [];

        public IServiceProvider Services { get; set; }

        public bool RunAtOnce { get; set; } = true;

        public async Task ScheduleAsync(IReadOnlyList<Func<IServiceProvider, Task>> work, CancellationToken cancellationToken = default)
        {
            _pending.AddRange(work);

            if (RunAtOnce)
            {
                await RunPendingAsync();
            }
        }

        public async Task RunPendingAsync()
        {
            var work = _pending.ToArray();
            _pending.Clear();

            foreach (var item in work)
            {
                await item(Services);
            }
        }
    }

    // A lock store that records when a checkout's lock is taken and released and how long it was waited for, and can't
    // give out the checkout locks whose key contains a fragment.
    private sealed class RecordingLock : IDistributedLock
    {
        private readonly List<string> _events;
        private readonly string _busyFragment;
        private readonly LocalLock _inner = new(NullLogger<LocalLock>.Instance);

        public RecordingLock(List<string> events, string busyFragment)
        {
            _events = events;
            _busyFragment = busyFragment;
        }

        public Dictionary<string, TimeSpan> SessionLockTimeouts { get; } = new(StringComparer.Ordinal);

        public Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
            => _inner.AcquireLockAsync(key, expiration);

        public async Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
        {
            if (!key.StartsWith(CheckoutConstants.SessionLockPrefix, StringComparison.Ordinal))
            {
                return await _inner.TryAcquireLockAsync(key, timeout, expiration);
            }

            var sessionId = key[CheckoutConstants.SessionLockPrefix.Length..];
            SessionLockTimeouts[key] = timeout;

            if (sessionId.Contains(_busyFragment, StringComparison.Ordinal))
            {
                return (null, false);
            }

            var (locker, locked) = await _inner.TryAcquireLockAsync(key, timeout, expiration);
            _events.Add("lock " + sessionId);

            return (new RecordingLocker(locker, () => _events.Add("release " + sessionId)), locked);
        }

        public Task<bool> IsLockAcquiredAsync(string key)
            => _inner.IsLockAcquiredAsync(key);

        private sealed class RecordingLocker : ILocker
        {
            private readonly ILocker _inner;
            private readonly Action _released;

            public RecordingLocker(ILocker inner, Action released)
            {
                _inner = inner;
                _released = released;
            }

            public async ValueTask DisposeAsync()
            {
                _released();
                await _inner.DisposeAsync();
            }

            public void Dispose()
            {
                _released();
                _inner.Dispose();
            }
        }
    }

    // A lock store that can't give out the locks whose key contains a fragment, and gives out every other one.
    private sealed class RefusingLock : IDistributedLock
    {
        private readonly string _refusedFragment;
        private readonly LocalLock _inner = new(NullLogger<LocalLock>.Instance);

        public RefusingLock(string refusedFragment)
            => _refusedFragment = refusedFragment;

        public Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
            => _inner.AcquireLockAsync(key, expiration);

        public Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
            => key.Contains(_refusedFragment, StringComparison.Ordinal)
                ? Task.FromResult<(ILocker, bool)>((null, false))
                : _inner.TryAcquireLockAsync(key, timeout, expiration);

        public Task<bool> IsLockAcquiredAsync(string key)
            => _inner.IsLockAcquiredAsync(key);
    }
}
