using System.Diagnostics.Metrics;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Controllers;
using CrestApps.OrchardCore.Checkout.Core.Handlers;
using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Core.Telemetry;
using CrestApps.OrchardCore.Checkout.Endpoints;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Jobs;
using CrestApps.OrchardCore.Checkout.Migrations;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.AgenticCommerce;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telemetry;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// The reconciliation sweep with the real engine and stores on a real SQLite database, because what it guards against is
/// invisible to a store in memory: a YesSql session whose save failed ignores every later save without an error.
/// </summary>
public sealed class CheckoutReconciliationSweepSqliteTests : IAsyncLifetime
{
    private const string ProviderKey = "bank";

    private static readonly DateTime _now = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-checkout-sweep-{Guid.NewGuid():N}.db");
    private readonly TestClock _clock = new(_now);
    private readonly SweepLog _log = new();
    private readonly Mock<ISavedPaymentMethodChargeService> _charges = new();
    private IStore _store;
    private ServiceProvider _services;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False;Default Timeout=2"));
        _store.RegisterIndexes([
            new CheckoutSessionIndexProvider(),
            new CheckoutSessionCustomerIndexProvider(),
            new PaymentAttemptIndexProvider(),
            new PaymentRefundIndexProvider(),
            new CheckoutTenderHoldIndexProvider(),
        ]);
        await _store.InitializeAsync(cancellationToken);

        await using (var connection = _store.Configuration.ConnectionFactory.CreateConnection())
        {
            await connection.OpenAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await CheckoutMigrationTestHelper.Create(new SchemaBuilder(_store.Configuration, transaction)).CreateAsync();
            await new CheckoutTenderMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
            await transaction.CommitAsync(cancellationToken);
        }

        _services = CreateServices();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);
    }

    [Fact]
    public async Task ACheckoutThatCannotBeFulfilled_DoesNotKeepTheLaterOnesFromBeingStored()
    {
        // Arrange: three buyers paid and left. What the one whose turn is first bought can't be delivered.
        string[] sessionIds = ["one", "two", "three"];
        await SeedPaidAsync(sessionIds);
        _log.WhenCompleting = sessionId =>
        {
            if (_log.Completing.Count == 1)
            {
                _log.Unfulfillable.Add(sessionId);
            }
        };

        // Act
        await SweepAsync();

        // Assert: the ones after it are completed for good, with what their completion wrote.
        var first = Assert.Single(_log.Unfulfillable);
        var later = sessionIds.Where(sessionId => sessionId != first).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(first, _log.Completing[0]);
        Assert.Equal(later, _log.Told.Order(StringComparer.Ordinal));
        Assert.Equal(CheckoutSessionStatus.PaymentPending, await GetStatusAsync(first));
        Assert.Equal((CheckoutSessionStatus.Completed, PaymentAttemptState.Succeeded), (await GetStatusAsync(later[0]), await GetPaymentAsync(later[0])));
        Assert.Equal((CheckoutSessionStatus.Completed, PaymentAttemptState.Succeeded), (await GetStatusAsync(later[1]), await GetPaymentAsync(later[1])));
        Assert.Equal(later, (await GetReceiptsAsync()).Order(StringComparer.Ordinal));

        // And their buyers don't hear of it again with the next run.
        await SweepAsync();
        Assert.Equal(later, _log.Told.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ACheckoutThatCannotBeFulfilled_DoesNotKeepAbandonedOnesFromExpiring()
    {
        // Arrange
        await SeedPaidAsync("unfulfillable");
        await SeedAsync(CreateCheckout("abandoned", CheckoutSessionStatus.Pending, _now.AddDays(-2)));
        _log.Unfulfillable.Add("unfulfillable");

        // Act
        await SweepAsync();
        await SweepAsync();

        // Assert: it expired once, and that was stored.
        Assert.Equal(CheckoutSessionStatus.Expired, await GetStatusAsync("abandoned"));
        Assert.Equal(["abandoned"], _log.Expired);
    }

    [Fact]
    public async Task ACheckoutThatCannotBeSaved_LeavesTheOnesBeforeAndAfterItStored()
    {
        // Arrange: something of the checkout whose turn is second was saved by someone else since it was read.
        string[] sessionIds = ["one", "two", "three"];
        await SeedPaidAsync(sessionIds);
        await SeedBalanceAsync();
        _log.WhenLoaded = sessionId =>
        {
            if (_log.Seen.Count == 2 && _log.Outdated.Count == 0)
            {
                _log.Outdated.Add(sessionId);
            }
        };

        // Act: the run shows that one of them failed.
        await Assert.ThrowsAsync<InvalidOperationException>(() => SweepAsync());

        // Assert: a completed checkout isn't completed again, so a receipt that is missing now is missing for good.
        var outdated = Assert.Single(_log.Outdated);
        var others = sessionIds.Where(sessionId => sessionId != outdated).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(CheckoutSessionStatus.PaymentPending, await GetStatusAsync(outdated));
        Assert.Equal((CheckoutSessionStatus.Completed, CheckoutSessionStatus.Completed), (await GetStatusAsync(others[0]), await GetStatusAsync(others[1])));
        Assert.Equal(others, (await GetReceiptsAsync()).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ACheckoutThatFailsInEveryRun_DoesNotKeepReturnsFromBeingPosted()
    {
        // Arrange
        await SeedPaidAsync("unfulfillable");
        await SeedReturnedAsync("returned");
        _log.Unfulfillable.Add("unfulfillable");

        // Act
        await SweepAsync();
        await SweepAsync();

        // Assert: it was posted once, and that was stored.
        Assert.Equal(["unfulfillable", "unfulfillable"], _log.Completing);
        Assert.Equal(["returned"], _log.PostedReturns);
        Assert.NotNull((await GetAttemptAsync("returned")).ReturnPostedUtc);
    }

    [Fact]
    public async Task AReturnWhoseSaveFails_DoesNotKeepTheOtherReturnsFromBeingPosted()
    {
        // Arrange: the bank took three payments back, and the books of the one posted first change at the same moment.
        await SeedReturnedAsync("first", "second", "third");
        await SeedBalanceAsync();
        _log.OutdatedReturns = 1;

        // Act
        await SweepAsync();

        // Assert
        var failed = Assert.Single(_log.FailedReturns);
        Assert.Equal(2, _log.PostedReturns.Count);
        Assert.Null((await GetAttemptAsync(failed)).ReturnPostedUtc);

        foreach (var sessionId in _log.PostedReturns)
        {
            Assert.NotNull((await GetAttemptAsync(sessionId)).ReturnPostedUtc);
        }

        // And the next run posts only the one that is left.
        await SweepAsync();
        Assert.Equal(3, _log.PostedReturns.Count);
        Assert.NotNull((await GetAttemptAsync(failed)).ReturnPostedUtc);
    }

    [Fact]
    public async Task AnAbandonedCheckoutBehindManyThatCannotExpire_ExpiresWithinTwoRuns()
    {
        // Arrange: 100 older checkouts were paid and then changed to ask for one more step, so they are never expired.
        await SeedAsync([.. Enumerable.Range(0, 100).Select(number => CreatePaidButIncomplete("paid-" + number, _now.AddDays(-3)))]);
        await SeedAsync(CreateCheckout("abandoned", CheckoutSessionStatus.Pending, _now.AddDays(-2)));

        // Act and assert: each run looks at one page.
        Assert.Equal(100, (await SweepAsync()).Count);
        Assert.Equal(["abandoned"], await SweepAsync());
        Assert.Equal(CheckoutSessionStatus.Expired, await GetStatusAsync("abandoned"));

        // Then it starts over.
        Assert.Equal(100, (await SweepAsync()).Count);
    }

    [Fact]
    public async Task WhenNoneAreLeftBehindTheLastOneRead_TheNextRunStartsOverAtOnce()
    {
        // Arrange: the first run stops after 100 of 101, and the one that was left ends before the next.
        await SeedAsync([.. Enumerable.Range(0, 101).Select(number => CreatePaidButIncomplete("paid-" + number, _now.AddDays(-3)))]);
        var first = await SweepAsync();

        await using (var session = _store.CreateSession())
        {
            var last = Assert.Single(await session.Query<CheckoutSession, CheckoutSessionIndex>(index => index.SessionId == "paid-100").ListAsync(TestContext.Current.CancellationToken));
            last.Status = CheckoutSessionStatus.Canceled;
            await session.SaveAsync(last, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Act
        var second = await SweepAsync();

        // Assert
        Assert.Equal(100, first.Count);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task APaidCheckoutBehindManyThatStillSettle_IsFulfilledWithinTwoRuns()
    {
        // Arrange: 100 bank debits take their days, and a buyer who paid moments later is still owed the purchase.
        await SeedAsync([.. Enumerable.Range(0, 100).Select(number => CreateSettling("settling-" + number, _now.AddHours(-3)))]);
        await SeedAsync(CreateCheckout("paid", CheckoutSessionStatus.PaymentPending, _now.AddMinutes(-10), CreateSucceededAttempt("paid")));

        // Act
        await SweepAsync();
        await SweepAsync();

        // Assert
        Assert.Equal(CheckoutSessionStatus.Completed, await GetStatusAsync("paid"));
        Assert.Equal(["paid"], _log.Told);
    }

    [Fact]
    public async Task ACheckoutThatFailedOnce_IsTriedAgain_WhileManyOthersStillSettle()
    {
        // Arrange: the oldest checkout can't be fulfilled yet. The others are saved again by every run that asks about them.
        await SeedPaidAsync("failing");
        await SeedAsync([.. Enumerable.Range(0, 150).Select(number => CreateSettling("settling-" + number, _now.AddHours(-3)))]);
        _log.Unfulfillable.Add("failing");
        await SweepAsync();
        _log.Unfulfillable.Clear();

        // Act: the rest of the others, then the oldest again.
        await SweepAsync();
        await SweepAsync();

        // Assert
        Assert.Equal(CheckoutSessionStatus.Completed, await GetStatusAsync("failing"));
        Assert.Equal(["failing"], _log.Told);
    }

    [Fact]
    public async Task WhatWaits_IsMeasuredTheSame_WhicheverCheckoutsHaveTheirTurn()
    {
        // Arrange: 101 paid checkouts can't be fulfilled, and the oldest has waited for three hours.
        string[] sessionIds = [.. Enumerable.Range(0, 101).Select(number => "unfulfillable-" + number)];
        _log.Unfulfillable.UnionWith(sessionIds);
        await SeedAsync([.. sessionIds.Select((sessionId, number) =>
            CreateCheckout(sessionId, CheckoutSessionStatus.PaymentPending, _now.AddHours(-3).AddMinutes(number), CreateSucceededAttempt(sessionId)))]);
        using var telemetry = new TelemetryCapture();

        // Act
        var looked = new[] { (await SweepAsync()).Count, (await SweepAsync()).Count };

        // Assert
        Assert.Equal([100, 1], looked);
        Assert.Equal(101, _log.Completing.Count);
        Assert.Equal([100d, 100d], ValuesOf(CheckoutTelemetry.PendingSessions));
        Assert.Equal([10_800d, 10_800d], ValuesOf(CheckoutTelemetry.OldestPendingAge));

        IEnumerable<double> ValuesOf(Instrument gauge)
            => telemetry.Measurements.Where(measurement => measurement.Instrument == gauge.Name).Select(measurement => measurement.Value);
    }

    [Fact]
    public async Task CheckoutsThatFitOnePage_AreAllLookedAtInEveryRun()
    {
        // Arrange
        await SeedAsync([.. Enumerable.Range(0, 100).Select(number => CreatePaidButIncomplete("paid-" + number, _now.AddDays(-3)))]);

        // Act
        var first = await SweepAsync();
        var second = await SweepAsync();

        // Assert
        Assert.Equal(100, first.Count);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task WhatFollowsACompletedCheckout_DoesNotUndoWhatItRecorded_WhenItFails()
    {
        // Arrange: the scheduled charge that waited for the payment can't go on just now.
        var attempt = CreateAttempt("charged");
        attempt.IsOffSession = true;
        attempt.ReferenceType = TransactionsConstants.ReferenceTypes.Transaction;
        attempt.ReferenceId = "transaction-1";
        await SeedAsync(CreateCheckout("charged", CheckoutSessionStatus.PaymentPending, _now.AddMinutes(-10), attempt));
        _charges
            .Setup(charges => charges.ResolveAsync("transaction-1", "attempt-charged", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("The lock could not be taken."));

        // Act: the run shows that something failed.
        await Assert.ThrowsAsync<InvalidOperationException>(() => SweepAsync());

        // Assert: the checkout isn't completed again, so its receipt has to be stored now.
        _charges.VerifyAll();
        Assert.Equal(CheckoutSessionStatus.Completed, await GetStatusAsync("charged"));
        Assert.Equal(["charged"], await GetReceiptsAsync());
    }

    [Fact]
    public async Task EveryCheckout_StartsWithTheUserTheSweepStartedWith()
    {
        // Arrange
        await SeedPaidAsync("first", "second", "third");
        var context = new DefaultHttpContext();
        context.Items["IsBackground"] = true;
        _services.GetRequiredService<IHttpContextAccessor>().HttpContext = context;

        var user = context.User;
        var users = new List<ClaimsPrincipal>();
        _log.WhenCompleted = sessionId =>
        {
            users.Add(context.User);
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, sessionId)], "Test"));
        };

        // Act
        await SweepAsync();

        // Assert
        Assert.Equal(["first", "second", "third"], _log.Told.Order(StringComparer.Ordinal));
        Assert.All(users, seen => Assert.Same(user, seen));
        Assert.Same(user, context.User);
    }

    [Fact]
    public async Task WorkDoneInARequest_KeepsWhoItSignedIn()
    {
        // Arrange
        var context = new DefaultHttpContext();
        _services.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        var buyer = new ClaimsPrincipal(new ClaimsIdentity("Test"));

        // Act
        await CheckoutScopes.RunAsync(_services, _ => Task.FromResult(context.User = buyer));

        // Assert
        Assert.Same(buyer, context.User);
    }

    [Fact]
    public async Task ASweepThatIsCanceled_StopsBeforeTheNextCheckout()
    {
        // Arrange
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await SeedPaidAsync("one", "two");
        _log.WhenCompleted = _ => stopping.Cancel();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SweepAsync(stopping.Token));

        // Assert: what the one whose turn was first completed is stored all the same.
        var completed = Assert.Single(_log.Told);
        var other = completed == "one" ? "two" : "one";

        Assert.Equal([completed], await GetReceiptsAsync());
        Assert.Equal((CheckoutSessionStatus.Completed, CheckoutSessionStatus.PaymentPending), (await GetStatusAsync(completed), await GetStatusAsync(other)));
    }

    [Fact]
    public async Task AReturn_ReportedBeforeItsCheckoutCouldBeCompleted_IsStored_AndTheCheckoutIsNeverCompletedOnThatMoney()
    {
        // Arrange: the payment cleared, the notice of it got lost, and what it paid for can't be delivered just now.
        await SeedPaidAsync("bought");
        _log.Unfulfillable.Add("bought");

        // Act: the bank takes the money back, and the provider says so twice.
        var first = await ReportReturnAsync("bought");
        var stored = await GetAttemptAsync("bought");
        var second = await ReportReturnAsync("bought");

        // Assert: "applied" is said of a return that is stored, once.
        Assert.Equal((PaymentResolutionStatus.Applied, PaymentResolutionStatus.AlreadyApplied), (first.Status, second.Status));
        Assert.Equal((PaymentAttemptState.Returned, "R01"), (stored.State, stored.ReturnCode));
        Assert.NotNull(stored.ReturnPostedUtc);
        Assert.Equal(["bought"], _log.PostedReturns);

        // And when it could be delivered at last, it isn't: the money is gone.
        _log.Unfulfillable.Clear();
        await SweepAsync();
        Assert.Equal(CheckoutSessionStatus.Failed, await GetStatusAsync("bought"));
        Assert.Empty(_log.Told);
        Assert.Equal(["bought"], _log.PostedReturns);
    }

    [Fact]
    public async Task AReturn_ReportedInAScopeThatSavesNothingAnyMore_IsAskedForAgain()
    {
        // Arrange: the scope the notice is handled in was rolled back before, by something else it did.
        await SeedAsync(CreateCheckout("bought", CheckoutSessionStatus.Completed, _now.AddMinutes(-10), CreateSucceededAttempt("bought")));

        // Act
        var first = await ReportReturnAsync("bought", isRolledBack: true);

        // Assert: nothing is stored, nobody is told, and the answer says so.
        Assert.Equal(PaymentResolutionStatus.TryAgain, first.Status);
        Assert.Equal(PaymentAttemptState.Succeeded, await GetPaymentAsync("bought"));
        Assert.Empty(_log.PostedReturns);

        // And the notice that comes again is recorded.
        var second = await ReportReturnAsync("bought");
        Assert.Equal(PaymentResolutionStatus.Applied, second.Status);
        Assert.Equal(PaymentAttemptState.Returned, await GetPaymentAsync("bought"));
        Assert.Equal(["bought"], _log.PostedReturns);
    }

    [Fact]
    public async Task ADeclinedCheckout_WhoseHandlersCannotSave_IsStillAnsweredToTheWaitingBuyer()
    {
        // Arrange: what the checkout held changes at the moment it is let go, while the buyer's page asks how the payment went.
        var declined = CreateCheckout("declined", CheckoutSessionStatus.PaymentPending, _now.AddMinutes(-10), CreateAttempt("declined"));
        declined.Session.OwnerId = "buyer-1";
        await SeedAsync(declined);
        await SeedBalanceAsync();
        _log.Declined.Add("declined");
        _log.OutdatedFailures.Add("declined");

        // Act
        var answer = await AskStatusAsync("declined", "buyer-1");

        // Assert: the payment failed, and the buyer is told that and why, also when what the checkout held can't be let go
        // the second time either.
        Assert.Equal(StatusCodes.Status200OK, answer.StatusCode);

        var told = JsonSerializer.SerializeToNode(((IValueHttpResult)answer).Value);
        Assert.Equal(("Failed", "The payment was declined."), (told["status"].GetValue<string>(), told["errorMessage"]?.GetValue<string>()));
        Assert.Equal((CheckoutSessionStatus.Failed, PaymentAttemptState.Failed), (await GetStatusAsync("declined"), await GetPaymentAsync("declined")));
        Assert.Equal(["declined", "declined"], _log.Failed);
        Assert.Empty(await GetReceiptsAsync());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ADeclinedCheckout_WhoseHandlersCouldNotSaveOnce_LetsGoOfTheGiftCardItHeld(bool isNoticedByAHandler, bool isPaymentOutdatedFirst)
    {
        // Arrange: a gift card pays a part, the bank refuses the rest, and the first save of what is let go is refused. A
        // handler that reads something saves what is waiting first, so it can be the one that notices.
        await SeedDeclinedWithGiftCardAsync();
        _log.OutdatedFailuresOnce.Add("declined");
        _log.ReadsAfterFailure = isNoticedByAHandler;

        if (isPaymentOutdatedFirst)
        {
            // Before that, the save that would have stored the decline is refused as well, so the buyer's page asks again.
            _log.OutdatedPaymentsOnce.Add("declined");

            Assert.Equal("Pending", GetStatus(await AskStatusAsync("declined", "buyer-1")));
            Assert.Equal((CheckoutSessionStatus.PaymentPending, 10m), (await GetStatusAsync("declined"), await GetHeldOnGiftCardAsync()));
        }

        // Act
        var answer = await AskStatusAsync("declined", "buyer-1");

        // Assert: the buyer is told, and can use the gift card in the next checkout.
        Assert.Equal((StatusCodes.Status200OK, "Failed"), (answer.StatusCode, GetStatus(answer)));
        Assert.Equal(0m, await GetHeldOnGiftCardAsync());
        Assert.Equal(["declined"], await GetReceiptsAsync());
    }

    [Theory]
    [InlineData(false, "The payment was declined.", 0)]
    [InlineData(true, "We could not complete your purchase. Please try again, or contact us if the problem continues.", 10)]
    public async Task ADeclinedCheckout_SubmittedWithoutTheScript_IsToldWhatIsStored(bool isPaymentOutdatedFirst, string expected, int expectedHeld)
    {
        // Arrange: the buyer submits the last step, and this page isn't asked again by itself.
        await SeedDeclinedWithGiftCardAsync();
        _log.OutdatedFailuresOnce.Add("declined");

        if (isPaymentOutdatedFirst)
        {
            _log.OutdatedPaymentsOnce.Add("declined");
        }

        // Act
        var told = await SubmitAsync("declined");

        // Assert: "declined" once that is stored, and "try again" while the checkout can still be paid.
        Assert.Equal([expected], told);
        Assert.Equal(expectedHeld, await GetHeldOnGiftCardAsync());
    }

    [Fact]
    public async Task APaidCheckout_WhoseSaveWasRefused_IsCompletedByTheNextRequestOfTheBuyersPage()
    {
        // Arrange: the payment is saved by someone else at the moment the bank says it cleared.
        var bought = CreateCheckout("bought", CheckoutSessionStatus.PaymentPending, _now.AddMinutes(-10), CreateAttempt("bought"));
        bought.Session.OwnerId = "buyer-1";
        await SeedAsync(bought);
        _log.OutdatedPaymentsOnce.Add("bought");

        // Act 1
        var first = await AskStatusAsync("bought", "buyer-1");

        // Assert 1: the page keeps waiting. What follows a completed checkout is saved with the request that completes it, so
        // it isn't completed where only an answer is looked up.
        Assert.Equal((StatusCodes.Status200OK, "Pending"), (first.StatusCode, GetStatus(first)));
        Assert.Equal(CheckoutSessionStatus.PaymentPending, await GetStatusAsync("bought"));
        Assert.Empty(_log.Told);

        // Act 2
        var second = await AskStatusAsync("bought", "buyer-1");

        // Assert 2: completed once, and what follows it is stored.
        Assert.Equal("Completed", GetStatus(second));
        Assert.Equal(["bought"], _log.Told);
        Assert.Equal(["bought"], await GetReceiptsAsync());
    }

    [Fact]
    public async Task ADeclinedCheckout_WhoseHandlerFailedOnce_IsHandledAgain()
    {
        // Arrange: a handler fails for a reason of its own, which doesn't keep the other handlers' work from being saved.
        await SeedDeclinedWithGiftCardAsync();
        _log.FailingFailuresOnce.Add("declined");

        // Act
        var answer = await AskStatusAsync("declined", "buyer-1");

        // Assert: what it didn't do the first time is done.
        Assert.Equal(StatusCodes.Status200OK, answer.StatusCode);
        Assert.Equal(["declined"], await GetReceiptsAsync());
        Assert.Equal(0m, await GetHeldOnGiftCardAsync());
    }

    [Fact]
    public async Task ADeclinedCheckout_IsStillAnswered_WhenNothingMoreCanBeDoneForIt()
    {
        // Arrange: the locks can't be reached any more once the payment was declined.
        await SeedDeclinedWithGiftCardAsync();
        _log.LocksLeft = 1;

        // Act
        var answer = await AskStatusAsync("declined", "buyer-1");

        // Assert
        Assert.Equal(StatusCodes.Status200OK, answer.StatusCode);
        Assert.Equal("The payment was declined.", JsonSerializer.SerializeToNode(((IValueHttpResult)answer).Value)["errorMessage"].GetValue<string>());
    }

    [Fact]
    public async Task AFailedPayment_WhoseHandlersCannotSave_EndsTheWorkOfItsScope_AndIsReportedAgain()
    {
        // Arrange: a scheduled charge waits for a payment that fails.
        var attempt = CreateAttempt("charged");
        attempt.IsOffSession = true;
        attempt.ReferenceType = TransactionsConstants.ReferenceTypes.Transaction;
        attempt.ReferenceId = "transaction-1";
        await SeedAsync(CreateCheckout("charged", CheckoutSessionStatus.PaymentPending, _now.AddMinutes(-10), attempt));
        await SeedBalanceAsync();
        _log.Declined.Add("charged");
        _log.OutdatedFailures.Add("charged");

        // Act 1: the conflict has to be thrown. The scope saves nothing any more, so a caller that went on would tell the payer
        // of an outcome, or charge a payment method, without a record of it.
        await Assert.ThrowsAsync<ConcurrencyException>(() => ReportFailureAsync("charged"));

        // Assert 1
        Assert.Equal(PaymentAttemptState.Failed, await GetPaymentAsync("charged"));
        _charges.VerifyNoOtherCalls();

        // Act 2: the provider reports it again.
        var second = await ReportFailureAsync("charged");

        // Assert 2: the charge goes on now, once.
        Assert.Equal(PaymentResolutionStatus.AlreadyApplied, second.Status);
        _charges.Verify(charges => charges.ResolveAsync("transaction-1", "attempt-charged", It.IsAny<CancellationToken>()), Times.Once());
    }

    // Runs the job the way Orchard Core does, in a scope that is saved when the job is done, and returns the checkouts it
    // looked at.
    private async Task<SortedSet<string>> SweepAsync(CancellationToken? cancellationToken = null)
    {
        _log.Seen.Clear();

        await using var scope = _services.CreateAsyncScope();
        await new CheckoutReconciliationJob(_clock).RunAsync(scope.ServiceProvider, cancellationToken ?? TestContext.Current.CancellationToken);
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return new SortedSet<string>(_log.Seen, StringComparer.Ordinal);
    }

    private Task<PaymentResolutionResult> ReportReturnAsync(string sessionId, bool isRolledBack = false)
        => ReportAsync(sessionId, (resolution, payment) =>
        {
            payment.ReasonCode = "R01";
            payment.Reason = "Insufficient funds";

            return resolution.ReturnedAsync(payment, TestContext.Current.CancellationToken);
        }, isRolledBack);

    private Task<PaymentResolutionResult> ReportFailureAsync(string sessionId)
        => ReportAsync(sessionId, (resolution, payment) => resolution.FailedAsync(payment, TestContext.Current.CancellationToken));

    // Asks how a payment went as the checkout's page does, signed in as the buyer.
    private async Task<IStatusCodeHttpResult> AskStatusAsync(string sessionId, string userId)
    {
        await using var scope = _services.CreateAsyncScope();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test")),
        };
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = httpContext;

        var status = typeof(PaymentEndpoints).GetMethod("StatusAsync", BindingFlags.NonPublic | BindingFlags.Static);
        var result = await (Task<IResult>)status.Invoke(null,
        [
            sessionId,
            httpContext,
            scope.ServiceProvider.GetRequiredService<ICheckoutEngine>(),
            scope.ServiceProvider.GetRequiredService<ICheckoutSessionStore>(),
            TestAttemptLimiters.Allowing(),
            TestContext.Current.CancellationToken,
        ]);

        // As at the end of a request.
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
    }

    // Completes a checkout as submitting its last step does, and returns the errors the buyer is shown.
    private async Task<string[]> SubmitAsync(string sessionId)
    {
        await using var scope = _services.CreateAsyncScope();
        var told = new List<string>();
        var notifier = new Mock<INotifier>();
        notifier
            .Setup(value => value.AddAsync(NotifyType.Error, It.IsAny<LocalizedHtmlString>()))
            .Callback((NotifyType _, LocalizedHtmlString message) =>
            {
                using var text = new StringWriter();
                message.WriteTo(text, HtmlEncoder.Default);
                told.Add(text.ToString());
            })
            .Returns(ValueTask.CompletedTask);

        var controller = new CheckoutController(
            scope.ServiceProvider.GetRequiredService<ICheckoutSessionStore>(),
            scope.ServiceProvider.GetRequiredService<ICheckoutEngine>(),
            Mock.Of<ICheckoutPaymentReleaseService>(),
            Mock.Of<IDisplayManager<CheckoutFlow>>(),
            Mock.Of<IUpdateModelAccessor>(),
            Mock.Of<IShapeFactory>(),
            notifier.Object,
            scope.ServiceProvider.GetRequiredService<ISiteService>(),
            _clock,
            NullLogger<CheckoutController>.Instance,
            new PassThroughHtmlLocalizer<CheckoutController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider } },
            Url = Mock.Of<IUrlHelper>(),
        };

        var complete = typeof(CheckoutController).GetMethod("CompleteAsync", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsType<RedirectToRouteResult>(await (Task<IActionResult>)complete.Invoke(controller, [sessionId]));
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return [.. told];
    }

    private static string GetStatus(IStatusCodeHttpResult answer)
        => JsonSerializer.SerializeToNode(((IValueHttpResult)answer).Value)["status"].GetValue<string>();

    // Reports what became of a payment as a provider's notice does, in a request of its own that is saved at its end.
    private async Task<PaymentResolutionResult> ReportAsync(
        string sessionId,
        Func<IPaymentResolutionService, PaymentResolutionContext, Task<PaymentResolutionResult>> report,
        bool isRolledBack = false)
    {
        await using var scope = _services.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<ISession>();

        if (isRolledBack)
        {
            await session.CancelAsync();
        }

        var result = await report(
            scope.ServiceProvider.GetRequiredService<IPaymentResolutionService>(),
            new PaymentResolutionContext { PaymentAttemptId = "attempt-" + sessionId, ProviderKey = ProviderKey });
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }

    // Checkouts whose payment was begun ten minutes ago and has gone through at the provider since.
    private Task SeedPaidAsync(params string[] sessionIds)
        => SeedAsync([.. sessionIds.Select(sessionId => CreateCheckout(sessionId, CheckoutSessionStatus.PaymentPending, _now.AddMinutes(-10), CreateAttempt(sessionId)))]);

    private Task SeedReturnedAsync(params string[] sessionIds)
        => SeedAsync([.. sessionIds.Select(sessionId =>
        {
            var attempt = CreateAttempt(sessionId);
            attempt.State = PaymentAttemptState.Returned;
            attempt.TransactionId = "txn-" + sessionId;
            attempt.ReturnedUtc = _now.AddMinutes(-10);

            return CreateCheckout(sessionId, CheckoutSessionStatus.Completed, _now.AddMinutes(-10), attempt);
        })]);

    // Money was taken, and the checkout asks for a step its buyer never filled in: it neither completes nor expires.
    private static SeededCheckout CreatePaidButIncomplete(string sessionId, DateTime modifiedUtc)
    {
        var checkout = CreateCheckout(sessionId, CheckoutSessionStatus.Pending, modifiedUtc, CreateSucceededAttempt(sessionId));
        checkout.Session.Steps.Insert(0, new CheckoutFlowStep { Key = "address", Order = 0, CollectData = true });

        return checkout;
    }

    private static PaymentAttempt CreateSucceededAttempt(string sessionId)
    {
        var attempt = CreateAttempt(sessionId);
        attempt.State = PaymentAttemptState.Succeeded;
        attempt.TransactionId = "txn-" + sessionId;
        attempt.ConfirmedAmount = attempt.ExpectedAmount;

        return attempt;
    }

    private static SeededCheckout CreateSettling(string sessionId, DateTime modifiedUtc)
    {
        var attempt = CreateAttempt(sessionId);
        attempt.SettlingUtc = modifiedUtc;

        return CreateCheckout(sessionId, CheckoutSessionStatus.PaymentPending, modifiedUtc, attempt);
    }

    private static PaymentAttempt CreateAttempt(string sessionId)
        => new()
        {
            ItemId = "attempt-" + sessionId,
            SessionId = sessionId,
            ProviderKey = ProviderKey,
            ProviderReference = "ref-" + sessionId,
            ObligationId = CheckoutObligations.OneTime,
            ExpectedAmount = 30m,
            Currency = "USD",
            State = PaymentAttemptState.Pending,
        };

    private static SeededCheckout CreateCheckout(string sessionId, CheckoutSessionStatus status, DateTime modifiedUtc, PaymentAttempt attempt = null)
    {
        var session = new CheckoutSession
        {
            SessionId = sessionId,
            Status = status,
            Currency = "USD",
            CreatedUtc = modifiedUtc,
            ModifiedUtc = modifiedUtc,
        };

        session.Put(new CheckoutInvoice
        {
            Currency = "USD",
            InitialPaymentAmount = 30m,
            DueNow = 30m,
            GrandTotal = 30m,
            LineItems = [new CheckoutLineItem { ItemId = "item", Quantity = 1, UnitPrice = 30m }],
        });

        return new SeededCheckout(session, attempt);
    }

    private async Task SeedAsync(params SeededCheckout[] checkouts)
    {
        await using var session = _store.CreateSession();

        foreach (var checkout in checkouts)
        {
            await session.SaveAsync(checkout.Session, cancellationToken: TestContext.Current.CancellationToken);

            if (checkout.Attempt is not null)
            {
                await new PaymentAttemptStore(session, new TestClock(checkout.Session.ModifiedUtc)).CreateAsync(checkout.Attempt, TestContext.Current.CancellationToken);
            }
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // A record that was saved twice, so a copy from before the second save is refused.
    private async Task SeedBalanceAsync()
    {
        for (var saves = 0; saves < 2; saves++)
        {
            await using var session = _store.CreateSession();
            var balance = await session.Query<Balance>().FirstOrDefaultAsync(TestContext.Current.CancellationToken) ?? new Balance();
            balance.Changes++;
            await session.SaveAsync(balance, checkConcurrency: true, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
    }

    // A checkout of "buyer-1" that a gift card pays a part of, and whose bank refuses the rest.
    private async Task SeedDeclinedWithGiftCardAsync()
    {
        var declined = CreateCheckout("declined", CheckoutSessionStatus.PaymentPending, _now.AddMinutes(-10), CreateAttempt("declined"));
        declined.Session.OwnerId = "buyer-1";
        await SeedAsync(declined);
        await SeedGiftCardHoldAsync("declined", 10m);
        await SeedBalanceAsync();
        _log.Declined.Add("declined");

        Assert.Equal(10m, await GetHeldOnGiftCardAsync());
    }

    // What the checkout's gift card pays, held from the moment its payment was begun.
    private async Task SeedGiftCardHoldAsync(string sessionId, decimal amount)
    {
        await using var session = _store.CreateSession();
        await session.SaveAsync(
            new CheckoutTenderHold
            {
                ItemId = "hold-" + sessionId,
                SessionId = sessionId,
                ProviderKey = "gift-card",
                Reference = "card-1",
                Currency = "USD",
                Amount = amount,
                Status = CheckoutTenderHoldStatus.Held,
                CreatedUtc = _now,
            },
            cancellationToken: TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // What another checkout can't use of the gift card.
    private async Task<decimal> GetHeldOnGiftCardAsync()
    {
        await using var scope = _services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<ICheckoutTenderLedger>().GetHeldByOthersAsync("gift-card", "card-1", "another", TestContext.Current.CancellationToken);
    }

    private static async Task SaveOutdatedBalanceAsync(ISession session, CancellationToken cancellationToken)
    {
        var balance = await session.Query<Balance>().FirstOrDefaultAsync(cancellationToken);
        balance.Version--;
        balance.Changes++;
        await session.SaveAsync(balance, checkConcurrency: true, cancellationToken: cancellationToken);
    }

    private async Task<CheckoutSessionStatus> GetStatusAsync(string sessionId)
    {
        await using var session = _store.CreateSession();

        return Assert.Single(await session.Query<CheckoutSession, CheckoutSessionIndex>(index => index.SessionId == sessionId).ListAsync(TestContext.Current.CancellationToken)).Status;
    }

    private async Task<PaymentAttemptState> GetPaymentAsync(string sessionId)
        => (await GetAttemptAsync(sessionId)).State;

    private async Task<PaymentAttempt> GetAttemptAsync(string sessionId)
    {
        await using var session = _store.CreateSession();

        return Assert.Single(await session.Query<PaymentAttempt, PaymentAttemptIndex>(index => index.SessionId == sessionId).ListAsync(TestContext.Current.CancellationToken));
    }

    private async Task<string[]> GetReceiptsAsync()
    {
        await using var session = _store.CreateSession();

        return [.. (await session.Query<Receipt>().ListAsync(TestContext.Current.CancellationToken)).Select(receipt => receipt.SessionId).Order(StringComparer.Ordinal)];
    }

    private ServiceProvider CreateServices()
    {
        var granted = new Mock<IDistributedLock>();
        granted
            .Setup(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync(() => _log.LocksLeft-- == 0 ? throw new IOException("The locks can't be reached.") : (Mock.Of<ILocker>(), true));

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddOptions();
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        services.AddSingleton(Mock.Of<IClientIPAddressAccessor>());
        services.AddSingleton(Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(new SiteSettings())));
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddSingleton<IClock>(_clock);
        services.AddSingleton(granted.Object);
        services.AddSingleton(_log);
        services.AddSingleton(_store);
        services.AddSingleton<ICheckoutPaymentProvider, Bank>();
        services.AddSingleton(Mock.Of<ICheckoutRecurringPaymentProviderResolver>());
        services.AddSingleton(Mock.Of<ICheckoutRefundService>());
        services.AddSingleton(_charges.Object);

        services.AddScoped(provider => provider.GetRequiredService<IStore>().CreateSession());
        services.AddScoped<GuestSessionTokenManager>();
        services.AddScoped<ICheckoutPaymentProviderResolver, CheckoutPaymentProviderResolver>();
        services.AddScoped<IPaymentAttemptStore, PaymentAttemptStore>();
        services.AddScoped<IPaymentRefundStore, PaymentRefundStore>();
        services.AddScoped<ICheckoutSessionStore, CheckoutSessionStore>();
        services.AddScoped<ICheckoutReconciliationService, CheckoutReconciliationService>();
        services.AddScoped<ICheckoutEngine, DefaultCheckoutEngine>();
        services.AddScoped<IPaymentResolutionService, DefaultPaymentResolutionService>();
        services.AddScoped<ICheckoutHandler, TenderCheckoutHandler>();
        services.AddScoped<ICheckoutHandler, Fulfillment>();
        services.AddScoped<ICheckoutTenderLedger, CheckoutTenderLedger>();
        services.AddScoped<IPaymentEvent, Books>();

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private sealed record SeededCheckout(CheckoutSession Session, PaymentAttempt Attempt);

    /// <summary>
    /// What happened during the runs, and what a test makes go wrong.
    /// </summary>
    private sealed class SweepLog
    {
        public HashSet<string> Unfulfillable { get; } = [];

        public List<string> Completing { get; } = [];

        // The buyers who got the e-mail that says their purchase is complete.
        public List<string> Told { get; } = [];

        public List<string> Expired { get; } = [];

        public HashSet<string> Seen { get; } = [];

        // The checkouts whose save is refused, because of something someone else saved since.
        public HashSet<string> Outdated { get; } = [];

        // The checkouts whose payment the bank refuses.
        public HashSet<string> Declined { get; } = [];

        // The checkouts of which what follows their failure can't be saved, because of something someone else saved since.
        public HashSet<string> OutdatedFailures { get; } = [];

        // The same, but only the first time.
        public HashSet<string> OutdatedFailuresOnce { get; } = [];

        public bool ReadsAfterFailure { get; set; }

        // The checkouts of which a handler of their failure fails, the first time.
        public HashSet<string> FailingFailuresOnce { get; } = [];

        // The checkouts whose payment is saved by someone else while the bank is asked about it, the first time.
        public HashSet<string> OutdatedPaymentsOnce { get; } = [];

        // How many locks can still be taken, or null when all can.
        public int? LocksLeft { get; set; }

        public List<string> Failed { get; } = [];

        public int OutdatedReturns { get; set; }

        public List<string> FailedReturns { get; } = [];

        public List<string> PostedReturns { get; } = [];

        public Action<string> WhenCompleted { get; set; }

        public Action<string> WhenCompleting { get; set; }

        public Action<string> WhenLoaded { get; set; }
    }

    /// <summary>
    /// What a completed checkout writes after its status is stored, as the settlement of a transaction is.
    /// </summary>
    private sealed class Receipt
    {
        public long Id { get; set; }

        public string SessionId { get; set; }
    }

    private sealed class Balance
    {
        public long Id { get; set; }

        public long Version { get; set; }

        public int Changes { get; set; }
    }

    /// <summary>
    /// Takes every payment, except the ones that settle for days and the ones a test says it refuses.
    /// </summary>
    private sealed class Bank : ICheckoutPaymentProvider
    {
        private readonly SweepLog _log;

        public Bank(SweepLog log)
        {
            _log = log;
        }

        public string Key => ProviderKey;

        public string DisplayName => "Bank";

        public PaymentProviderCapabilities Capabilities { get; } = new() { SupportsOneTimePayments = true };

        public Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
        {
            if (_log.OutdatedPaymentsOnce.Remove(context.Attempt.SessionId))
            {
                // Not the version that is stored. (One of 0 isn't compared.)
                context.Attempt.Version++;
            }

            return Task.FromResult(new PaymentVerificationResult
            {
                Status = _log.Declined.Contains(context.Attempt.SessionId)
                    ? PaymentStatus.Failed
                    : context.Attempt.SettlingUtc.HasValue
                        ? PaymentStatus.Processing
                        : PaymentStatus.Succeeded,
                TransactionId = "txn-" + context.Attempt.SessionId,
                ReportsAuthoritativeAmount = true,
                Amount = context.Attempt.ExpectedAmount,
                Currency = context.Attempt.Currency,
            });
        }

        public Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(PaymentCancelResult.Success());
    }

    private sealed class Fulfillment : CheckoutHandlerBase
    {
        private readonly SweepLog _log;
        private readonly ISession _session;

        public Fulfillment(SweepLog log, ISession session)
        {
            _log = log;
            _session = session;
        }

        public override async Task LoadedAsync(CheckoutFlowLoadedContext context)
        {
            _log.Seen.Add(context.Flow.Session.SessionId);
            _log.WhenLoaded?.Invoke(context.Flow.Session.SessionId);

            if (_log.Outdated.Contains(context.Flow.Session.SessionId))
            {
                await SaveOutdatedBalanceAsync(_session, TestContext.Current.CancellationToken);
            }
        }

        public override Task CompletingAsync(CheckoutFlowCompletingContext context)
        {
            var sessionId = context.Flow.Session.SessionId;

            _log.Completing.Add(sessionId);
            _log.WhenCompleting?.Invoke(sessionId);

            return _log.Unfulfillable.Contains(sessionId)
                ? throw new InvalidOperationException("The user name was taken.")
                : Task.CompletedTask;
        }

        public override async Task CompletedAsync(CheckoutFlowCompletedContext context)
        {
            var sessionId = context.Flow.Session.SessionId;

            await _session.SaveAsync(new Receipt { SessionId = sessionId });
            _log.Told.Add(sessionId);
            _log.WhenCompleted?.Invoke(sessionId);
        }

        public override async Task FailedAsync(CheckoutFlowFailedContext context)
        {
            var sessionId = context.Flow.Session.SessionId;

            _log.Failed.Add(sessionId);

            if (_log.FailingFailuresOnce.Remove(sessionId))
            {
                throw new InvalidOperationException("The failure can't be handled.");
            }

            await _session.SaveAsync(new Receipt { SessionId = sessionId });

            if (_log.OutdatedFailures.Contains(sessionId) || _log.OutdatedFailuresOnce.Remove(sessionId))
            {
                await SaveOutdatedBalanceAsync(_session, TestContext.Current.CancellationToken);
            }

            if (_log.ReadsAfterFailure)
            {
                await _session.Query<Balance>().FirstOrDefaultAsync(TestContext.Current.CancellationToken);
            }
        }

        public override Task ExpiredAsync(CheckoutFlowExpiredContext context)
        {
            _log.Expired.Add(context.Flow.Session.SessionId);

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Books a returned payment. The save of the first ones can be refused.
    /// </summary>
    private sealed class Books : PaymentEventBase
    {
        private readonly SweepLog _log;
        private readonly ISession _session;

        public Books(SweepLog log, ISession session)
        {
            _log = log;
            _session = session;
        }

        public override async Task PaymentReturnedAsync(PaymentReturnedContext context, CancellationToken cancellationToken = default)
        {
            if (_log.OutdatedReturns-- > 0)
            {
                _log.FailedReturns.Add(context.CheckoutSessionId);
                await SaveOutdatedBalanceAsync(_session, cancellationToken);
                await _session.SaveChangesAsync(cancellationToken);
            }

            _log.PostedReturns.Add(context.CheckoutSessionId);
        }
    }
}
