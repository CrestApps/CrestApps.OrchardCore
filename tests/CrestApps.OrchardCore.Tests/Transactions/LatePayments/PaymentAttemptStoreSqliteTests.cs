using System.Security.Claims;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Transactions.LatePayments;

/// <summary>
/// The sweep, a webhook, the payer's browser and a person write the same payment, each in a scope of its own. These run on
/// a real store with two sessions, because a session hands out the copy it read before the other wrote, which a store in
/// memory never shows.
/// </summary>
public sealed class PaymentAttemptStoreSqliteTests
{
    private static readonly DateTime _now = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("while the provider is asked again")]
    [InlineData("just before it is saved")]
    public async Task NotTaken_WhenTheSweepRecordsTheMoneyMeanwhile_KeepsThePaymentAsTaken(string when)
    {
        await RunAsync(async store =>
        {
            // Arrange: a person opened the page while the payment had no answer.
            await using var page = store.CreateSession();
            var attempts = new PaymentAttemptStore(page, new TestClock(_now));
            var recordedBySweep = false;

            var engine = new Mock<ICheckoutEngine>();
            engine
                .Setup(value => value.TryCompleteAsync("session-1", It.IsAny<CancellationToken>()))
                .Returns(async () =>
                {
                    await SweepAsync("while the provider is asked again");

                    return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Pending };
                });

            var users = new Mock<IUserService>();
            users
                .Setup(value => value.GetUserByUniqueIdAsync("admin-1"))
                .Returns(async () =>
                {
                    await SweepAsync("just before it is saved");

                    return new User { UserId = "admin-1", UserName = "admin" };
                });

            var inFlight = new Mock<IPaymentsInFlight>();
            inFlight
                .Setup(value => value.FindAsync("transaction-1", It.IsAny<CancellationToken>()))
                .Returns(async () => await attempts.FindByIdAsync("attempt-1", TestContext.Current.CancellationToken));

            var clock = new TestClock(_now);
            var transactions = new FakeTransactionStore(new Transaction
            {
                ItemId = "transaction-1",
                OwnerId = "customer-1",
                OwnerKind = CustomerOwnerKind.Authenticated,
                Currency = "USD",
                TotalAmount = 100m,
                Status = TransactionStatus.Outstanding,
            });
            var commands = TransactionCommandServiceFactory.Create(
                TransactionManagerFactory.Create(transactions),
                clock,
                new ServiceCollection()
                    .AddSingleton<IPaymentAttemptStore>(attempts)
                    .AddSingleton(engine.Object)
                    .AddSingleton(inFlight.Object)
                    .BuildServiceProvider(),
                session: page,
                httpContextAccessor: new HttpContextAccessor
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "admin-1")], "test")),
                    },
                },
                userService: users.Object);

            // Act
            var result = await commands.ConfirmPaymentNotTakenAsync("transaction-1", TestContext.Current.CancellationToken);

            // Assert
            Assert.True(recordedBySweep);
            Assert.False(result.Succeeded);
            var stored = await ReadAsync(store);
            Assert.Equal((PaymentAttemptState.Succeeded, 100m), (stored.State, stored.ConfirmedAmount));

            async Task SweepAsync(string moment)
            {
                if (moment != when || recordedBySweep)
                {
                    return;
                }

                recordedBySweep = true;
                await ChangeAsync(store, attempt =>
                {
                    attempt.State = PaymentAttemptState.Succeeded;
                    attempt.IsUnanswered = false;
                    attempt.ConfirmedAmount = 100m;
                });
            }
        });
    }

    [Fact]
    public async Task UpdateAsync_OfACopyReadBeforeAnotherWasSaved_Throws()
    {
        await RunAsync(async store =>
        {
            // Arrange
            await using var session = store.CreateSession();
            var attempts = new PaymentAttemptStore(session, new TestClock(_now));
            var stale = await attempts.FindByIdAsync("attempt-1", TestContext.Current.CancellationToken);
            await ChangeAsync(store, attempt => attempt.State = PaymentAttemptState.Succeeded);

            // Act and assert
            stale.State = PaymentAttemptState.Failed;
            await Assert.ThrowsAsync<ConcurrencyException>(async () =>
            {
                await attempts.UpdateAsync(stale, TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            });
            Assert.Equal(PaymentAttemptState.Succeeded, (await ReadAsync(store)).State);
        });
    }

    [Fact]
    public async Task ReloadAsync_ReadsWhatAnotherSessionSaved_AndCanBeSavedAgain()
    {
        await RunAsync(async store =>
        {
            // Arrange
            await using var session = store.CreateSession();
            var attempts = new PaymentAttemptStore(session, new TestClock(_now));
            await attempts.FindByIdAsync("attempt-1", TestContext.Current.CancellationToken);
            await ChangeAsync(store, attempt => attempt.State = PaymentAttemptState.Succeeded);

            // Act
            var current = await attempts.ReloadAsync("attempt-1", TestContext.Current.CancellationToken);
            var state = current.State;
            current.FailureReason = "Seen";
            await attempts.UpdateAsync(current, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(PaymentAttemptState.Succeeded, state);
            var stored = await ReadAsync(store);
            Assert.Equal((PaymentAttemptState.Succeeded, "Seen"), (stored.State, stored.FailureReason));
        });
    }

    [Fact]
    public async Task GetOpenAsync_LeavesOutTheAttemptsThatAreOverOrNameTheirRecord_WhenAsked()
    {
        await RunAsync(async store =>
        {
            // Arrange
            await using var session = store.CreateSession();
            var attempts = new PaymentAttemptStore(session, new TestClock(_now));
            await attempts.CreateAsync(new PaymentAttempt { ItemId = "shared", ReferenceType = "Transaction", State = PaymentAttemptState.Pending }, TestContext.Current.CancellationToken);
            await attempts.CreateAsync(new PaymentAttempt { ItemId = "shared-over", ReferenceType = "Transaction", State = PaymentAttemptState.Failed }, TestContext.Current.CancellationToken);
            await attempts.CreateAsync(new PaymentAttempt { ItemId = "order", ReferenceType = "Order", State = PaymentAttemptState.Pending }, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var open = await attempts.GetOpenAsync("Transaction", withoutReferenceId: false, TestContext.Current.CancellationToken);
            var shared = await attempts.GetOpenAsync("Transaction", withoutReferenceId: true, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(["attempt-1", "shared"], open.Select(attempt => attempt.ItemId).Order());
            Assert.Equal(["shared"], shared.Select(attempt => attempt.ItemId));
        });
    }

    private static async Task RunAsync(Func<IStore, Task> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-attempts-{Guid.NewGuid():N}.db");
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={path};Pooling=False"));

        try
        {
            store.RegisterIndexes([new PaymentAttemptIndexProvider()]);
            await store.InitializeAsync(TestContext.Current.CancellationToken);

            await using (var session = store.CreateSession())
            {
                var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
                await CheckoutMigrationTestHelper.Create(new SchemaBuilder(store.Configuration, transaction)).CreateAsync();
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }

            await using (var session = store.CreateSession())
            {
                // Saved without the store, as one a version before this one kept: it has no version of its own.
                await session.SaveAsync(
                    new PaymentAttempt
                    {
                        ItemId = "attempt-1",
                        SessionId = "session-1",
                        ReferenceType = "Transaction",
                        ReferenceId = "transaction-1",
                        IdempotencyKey = "attempt-1",
                        State = PaymentAttemptState.Pending,
                        IsUnanswered = true,
                        Currency = "USD",
                        ExpectedAmount = 100m,
                        CreatedUtc = _now.AddHours(-3),
                        UpdatedUtc = _now.AddHours(-3),
                    },
                    cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await test(store);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    private static async Task ChangeAsync(IStore store, Action<PaymentAttempt> change)
    {
        await using var session = store.CreateSession();
        var attempts = new PaymentAttemptStore(session, new TestClock(_now));
        var attempt = await attempts.FindByIdAsync("attempt-1", TestContext.Current.CancellationToken);

        change(attempt);
        await attempts.UpdateAsync(attempt, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<PaymentAttempt> ReadAsync(IStore store)
    {
        await using var session = store.CreateSession();

        return await new PaymentAttemptStore(session, new TestClock(_now)).FindByIdAsync("attempt-1", TestContext.Current.CancellationToken);
    }
}
