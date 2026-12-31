using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// Undoing a checkout that took several payments, on a real store: each refund commits, which makes the YesSql session forget
/// the payments it read before, and what is written to such a copy afterwards isn't the payment in the database any more.
/// </summary>
public sealed class CheckoutCompensationSqliteTests : IAsyncLifetime
{
    private const string SessionId = "session-1";

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-compensation-{Guid.NewGuid():N}.db");
    private readonly TestClock _clock = new(new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc));
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new PaymentAttemptIndexProvider(), new CheckoutSessionIndexProvider()]);
        await _store.InitializeAsync(cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            await CheckoutMigrationTestHelper.Create(new SchemaBuilder(_store.Configuration, transaction)).CreateAsync();
            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            var checkout = new CheckoutSession { SessionId = SessionId, Status = CheckoutSessionStatus.PaymentPending, Currency = "USD" };
            checkout.Put(new CheckoutInvoice { Currency = "USD", InitialPaymentAmount = 30m, DueNow = 30m, GrandTotal = 30m });
            await session.SaveAsync(checkout, cancellationToken: cancellationToken);

            foreach (var id in new[] { "1", "2", "3" })
            {
                await new PaymentAttemptStore(session, _clock).CreateAsync(new PaymentAttempt
                {
                    ItemId = "attempt-" + id,
                    SessionId = SessionId,
                    ProviderKey = "card",
                    ObligationId = "obligation-" + id,
                    TransactionId = "pi_" + id,
                    ConfirmedAmount = 10m,
                    ConfirmedTaxAmount = 0.8m,
                    Currency = "USD",
                    State = PaymentAttemptState.Succeeded,
                }, cancellationToken);
            }

            await session.SaveChangesAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ARefundThatFailsBetweenOthers_StopsNoneOfThem_AndIsMarkedAsTold()
    {
        // Arrange: the refund service commits each refund, and reads the payments again for the next one.
        var cancellationToken = TestContext.Current.CancellationToken;
        var asked = new List<string>();
        var issues = new List<PaymentIssue>();

        await using (var session = _store.CreateSession())
        {
            var attempts = new PaymentAttemptStore(session, _clock);
            var refunds = new Mock<ICheckoutRefundService>();
            refunds
                .Setup(service => service.RequestRefundAsync(It.IsAny<RequestPaymentRefundContext>(), It.IsAny<CancellationToken>()))
                .Returns(async (RequestPaymentRefundContext context, CancellationToken token) =>
                {
                    asked.Add(context.OriginalTransactionId);
                    await attempts.GetBySessionAsync(context.SessionId, token);

                    if (context.OriginalTransactionId == "pi_2")
                    {
                        throw new InvalidOperationException("The refund is busy.");
                    }

                    await session.SaveChangesAsync(token);

                    return new PaymentRefund { Status = RefundStatus.Succeeded };
                });

            // Act
            var result = await CreateEngine(session, attempts, refunds.Object, issues).TryCompleteAsync(SessionId, cancellationToken);

            // Assert
            Assert.Equal(CheckoutCompletionStatus.Failed, result.Status);
        }

        Assert.Equal(["pi_1", "pi_2", "pi_3"], asked.Order());
        // The buyer paid the tax too, so it is in what staff are asked to give back.
        Assert.Equal((PaymentIssueKinds.RefundFailed, "pi_2", 10.8m), (Assert.Single(issues).Kind, issues[0].ProviderReference, issues[0].Amount));

        await using var check = _store.CreateSession();
        var saved = await new PaymentAttemptStore(check, _clock).GetBySessionAsync(SessionId, cancellationToken);
        Assert.Equal(3, saved.Count());
        Assert.Equal("attempt-2", Assert.Single(saved, attempt => attempt.ReportedIssues.Contains(PaymentIssueKinds.RefundFailed)).ItemId);
        Assert.Equal(CheckoutSessionStatus.Failed, (await Sessions(check).GetAsync(SessionId, cancellationToken)).Status);
    }

    /// <summary>
    /// The mark that staff were told is there to list a payment once. When it can't be written, the payment may be listed twice,
    /// but the others are still given back and the checkout still ends.
    /// </summary>
    [Fact]
    public async Task AMarkThatCantBeWritten_StopsNoRefund()
    {
        // Arrange
        var asked = new List<string>();
        var issues = new List<PaymentIssue>();
        var attempts = new Mock<IPaymentAttemptStore>();
        attempts.Setup(store => store.GetBySessionAsync(SessionId, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            .. new[] { "1", "2", "3" }.Select(id => new PaymentAttempt { ItemId = "attempt-" + id, SessionId = SessionId, ProviderKey = "card", ObligationId = "obligation-" + id, TransactionId = "pi_" + id, ConfirmedAmount = 10m, Currency = "USD", State = PaymentAttemptState.Succeeded }),
        ]);
        attempts.Setup(store => store.ReloadAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException("The database didn't answer."));

        var refunds = new Mock<ICheckoutRefundService>();
        refunds
            .Setup(service => service.RequestRefundAsync(It.IsAny<RequestPaymentRefundContext>(), It.IsAny<CancellationToken>()))
            .Callback((RequestPaymentRefundContext context, CancellationToken _) => asked.Add(context.OriginalTransactionId))
            .ReturnsAsync(new PaymentRefund { Status = RefundStatus.Failed });

        await using var session = _store.CreateSession();

        // Act
        var result = await CreateEngine(session, attempts.Object, refunds.Object, issues).TryCompleteAsync(SessionId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CheckoutCompletionStatus.Failed, result.Status);
        Assert.Equal(["pi_1", "pi_2", "pi_3"], asked);
        Assert.Equal(3, issues.Count);
    }

    private DefaultCheckoutEngine CreateEngine(ISession session, IPaymentAttemptStore attempts, ICheckoutRefundService refunds, List<PaymentIssue> issues)
    {
        var reconciliation = new Mock<ICheckoutReconciliationService>();
        reconciliation
            .Setup(service => service.ReconcileAsync(It.IsAny<CheckoutSession>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutReconciliationResult { HasAttempts = true, SettledObligationIds = { "obligation-1", "obligation-2", "obligation-3" }, FailedObligationIds = { "obligation-4" } });

        var recorder = new Mock<IPaymentIssueRecorder>();
        recorder
            .Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentIssue, CancellationToken>((issue, _) => issues.Add(issue))
            .ReturnsAsync(true);

        return new DefaultCheckoutEngine(
            Sessions(session),
            attempts,
            Mock.Of<ICheckoutPaymentProviderResolver>(),
            Mock.Of<ICheckoutRecurringPaymentProviderResolver>(),
            reconciliation.Object,
            refunds,
            [],
            new LocalLock(NullLogger<LocalLock>.Instance),
            session,
            _clock,
            NullLogger<DefaultCheckoutEngine>.Instance,
            paymentRecorders: new CheckoutPaymentRecorders(recorder.Object));
    }

    // The checkouts of this request, read and saved through its session.
    private static ICheckoutSessionStore Sessions(ISession session)
    {
        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken cancellationToken) => session.Query<CheckoutSession, CheckoutSessionIndex>(index => index.SessionId == id).FirstOrDefaultAsync(cancellationToken));
        sessions.Setup(store => store.GetAsync(It.IsAny<string>(), It.IsAny<CheckoutSessionStatus>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CheckoutSessionStatus status, CancellationToken cancellationToken) => session.Query<CheckoutSession, CheckoutSessionIndex>(index => index.SessionId == id && index.Status == status).FirstOrDefaultAsync(cancellationToken));
        sessions.Setup(store => store.SaveAsync(It.IsAny<CheckoutSession>(), It.IsAny<CancellationToken>()))
            .Returns((CheckoutSession checkout, CancellationToken cancellationToken) => session.SaveAsync(checkout, cancellationToken: cancellationToken));

        return sessions.Object;
    }
}
