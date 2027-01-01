using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Orders;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Migrations;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Timeline.Services;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Carts;

/// <summary>
/// Refunds of one order through a real YesSql store, each in a service scope and session of its own as a request is: what
/// the payment provider gives back is recorded, whoever else saves the order or asks for a refund at the same moment.
/// </summary>
public sealed class SimultaneousRefundsSqliteTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-refunds-{Guid.NewGuid():N}.db");
    private readonly FakeCheckoutPaymentRefundProvider _provider = new("test", context => PaymentRefundResult.Success("re_" + context.IdempotencyKey, context.Amount, context.Currency, GatewayMode.Testing));
    private readonly InMemoryTimelineService _timeline = new();
    private readonly EditingHandler _editor = new();
    private readonly Mock<ICheckoutTenderLedger> _balances = new();
    private IStore _store;
    private ServiceProvider _services;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new OrderIndexProvider(), new OrderReturnIndexProvider()], OrderConstants.CollectionName);
        _store.RegisterIndexes([new PaymentRefundIndexProvider()]);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(OrderConstants.CollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

            await new OrderMigrations(steps: null) { SchemaBuilder = schemaBuilder }.CreateAsync();
            await new OrderReturnMigrations(steps: null) { SchemaBuilder = schemaBuilder }.CreateAsync();
            await CheckoutMigrationTestHelper.Create(schemaBuilder).CreateAsync();
            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            await session.SaveAsync(
                new Order
                {
                    ItemId = "order-1",
                    OrderNumber = "261223-ABC123",
                    Status = OrderStatus.Paid,
                    Currency = "USD",
                    Total = 100m,
                    CheckoutSessionId = "session-1",
                    CustomerEmail = "pat@example.test",
                    CreatedUtc = _now,
                },
                false,
                OrderConstants.CollectionName,
                cancellationToken);

            await session.SaveAsync(
                new OrderReturn
                {
                    ItemId = "return-1",
                    Number = "RMA-1",
                    OrderId = "order-1",
                    Status = OrderReturnStatus.Approved,
                    Currency = "USD",
                    CreatedUtc = _now,
                },
                false,
                OrderConstants.CollectionName,
                cancellationToken);

            await session.SaveChangesAsync(cancellationToken);
        }

        _services = BuildServices();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);
    }

    [Fact]
    public async Task RefundsOfAnOrderAtTheSameMoment_AreAllRecorded()
    {
        // Act: every request read the order before any of them refunded it.
        var results = await AtTheSameMomentAsync([5m, 6m, 7m], async (services, amount, ready) =>
        {
            var order = await services.GetRequiredService<IOrderStore>().FindByIdAsync("order-1", TestContext.Current.CancellationToken);
            await ready();

            return await services.GetRequiredService<OrderOperationsService>().RefundAsync(order, amount, "Late", restock: false, "admin", TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.All(results, result => Assert.True(result.Succeeded, string.Join(' ', result.Errors)));

        var (order, _, refunds) = await ReadAsync();

        Assert.Equal([5m, 6m, 7m], _provider.Contexts.Select(context => context.Amount).Order());
        Assert.Equal([5m, 6m, 7m], refunds.Select(refund => refund.RefundGrossAmount).Order());
        Assert.All(refunds, refund => Assert.Equal(RefundStatus.Succeeded, refund.Status));
        Assert.Equal([5m, 6m, 7m], order.Refunds.Select(refund => refund.Amount).Order());

        var notes = _timeline.Of(new RecordRef(OrderConstants.RecordKind, "order-1"));

        Assert.Equal(3, notes.Count);
        Assert.All(notes, note => Assert.Equal("admin", note.AuthorName));
    }

    [Fact]
    public async Task RefundsOfAReturnAtTheSameMoment_GiveTheMoneyBackOnce()
    {
        // Act
        var results = await AtTheSameMomentAsync([5m, 6m, 7m], async (services, amount, ready) =>
        {
            var orderReturn = await services.GetRequiredService<IOrderReturnStore>().FindByIdAsync("return-1", TestContext.Current.CancellationToken);
            await ready();

            return await services.GetRequiredService<OrderReturnService>().RefundAsync(orderReturn, amount, "admin", TestContext.Current.CancellationToken);
        });

        // Assert: the first closes the return, and the others are told so before any money moves.
        Assert.Single(results, problems => problems.Count == 0);
        Assert.All(results.Where(problems => problems.Count > 0), problems => Assert.Equal("This return can't be refunded now.", Assert.Single(problems)));

        var (order, orderReturn, refunds) = await ReadAsync();
        var given = Assert.Single(_provider.Contexts).Amount;

        Assert.Equal(given, Assert.Single(refunds).RefundGrossAmount);
        Assert.Equal(given, Assert.Single(order.Refunds).Amount);
        Assert.Equal(given, orderReturn.RefundedAmount);
        Assert.Equal(OrderReturnStatus.Completed, orderReturn.Status);
    }

    [Fact]
    public async Task ARefund_IsRecordedOnWhatSomeoneElseSaved_WhenTheOrderChangesAtTheSameMoment()
    {
        // Arrange: someone changes the order between it being read to record the refund and being saved with it.
        _editor.EditOnce = async () =>
        {
            await using var scope = _services.CreateAsyncScope();
            var orders = scope.ServiceProvider.GetRequiredService<IOrderStore>();
            var other = await orders.FindByIdAsync("order-1", TestContext.Current.CancellationToken);

            other.CustomerEmail = "new@example.test";
            await orders.UpdateAsync(other, TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        };

        // Act
        var problems = await RefundReturnAsync(9m);

        // Assert
        Assert.Empty(problems);

        var (order, orderReturn, _) = await ReadAsync();

        Assert.Equal(9m, Assert.Single(order.Refunds).Amount);
        Assert.Equal("new@example.test", order.CustomerEmail);
        Assert.Equal(9m, orderReturn.RefundedAmount);
        Assert.Single(_provider.Contexts);
    }

    [Fact]
    public async Task WhatGoesBackOnAGiftCard_IsAddedToTheCardRefund_OfTheSameOrder()
    {
        // Arrange: 100 on the card and 20 on a gift card.
        _balances
            .Setup(ledger => ledger.GetRedeemedAsync("session-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CheckoutTenderHold { ProviderKey = "gift-card", Description = "Gift card ending 4F2K", Currency = "USD", Amount = 20m }]);
        _balances
            .Setup(ledger => ledger.ReturnAsync("session-1", It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, decimal amount, string _, CancellationToken _) => amount);

        // Act
        var problems = await RefundReturnAsync(120m);

        // Assert
        Assert.Empty(problems);

        var (order, orderReturn, _) = await ReadAsync();

        Assert.Equal([20m, 100m], order.Refunds.Select(refund => refund.Amount).Order());
        Assert.Equal(120m, orderReturn.RefundedAmount);
    }

    [Fact]
    public async Task ARefund_StaysRecorded_WhenTheRequestThatMadeItIsLetGo()
    {
        // Act
        await using (var scope = _services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ICheckoutRefundService>().RequestRefundAsync(
                new RequestPaymentRefundContext { SessionId = "session-1", OriginalTransactionId = "pi_1", Amount = 8m },
                TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<ISession>().CancelAsync();
        }

        // Assert
        var (order, _, refunds) = await ReadAsync();

        Assert.Equal(RefundStatus.Succeeded, Assert.Single(refunds).Status);
        Assert.Equal(8m, Assert.Single(order.Refunds).Amount);
    }

    [Fact]
    public async Task NoMoneyGoesBack_WhenTheRefundCantBeRecordedFirst()
    {
        await using var scope = _services.CreateAsyncScope();

        // Arrange: a session that failed to save saves nothing any more, and doesn't say so.
        await scope.ServiceProvider.GetRequiredService<ISession>().CancelAsync();

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<ICheckoutRefundService>().RequestRefundAsync(
            new RequestPaymentRefundContext { SessionId = "session-1", OriginalTransactionId = "pi_1", Amount = 8m },
            TestContext.Current.CancellationToken));

        Assert.Empty(_provider.Contexts);
        Assert.Empty((await ReadAsync()).Refunds);
    }

    // Runs a request for each amount, and lets none go on until all of them read what they refund.
    private async Task<TResult[]> AtTheSameMomentAsync<TResult>(decimal[] amounts, Func<IServiceProvider, decimal, Func<Task>, Task<TResult>> request)
    {
        var waiting = amounts.Length;
        var allRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task Ready()
        {
            if (Interlocked.Decrement(ref waiting) == 0)
            {
                allRead.SetResult();
            }

            return allRead.Task;
        }

        return await Task.WhenAll(amounts.Select(amount => Task.Run(async () =>
        {
            await using var scope = _services.CreateAsyncScope();

            return await request(scope.ServiceProvider, amount, Ready);
        })));
    }

    private async Task<IReadOnlyList<string>> RefundReturnAsync(decimal amount)
    {
        await using var scope = _services.CreateAsyncScope();
        var orderReturn = await scope.ServiceProvider.GetRequiredService<IOrderReturnStore>().FindByIdAsync("return-1", TestContext.Current.CancellationToken);

        return await scope.ServiceProvider.GetRequiredService<OrderReturnService>().RefundAsync(orderReturn, amount, "admin", TestContext.Current.CancellationToken);
    }

    private async Task<(Order Order, OrderReturn Return, IReadOnlyList<PaymentRefund> Refunds)> ReadAsync()
    {
        await using var scope = _services.CreateAsyncScope();

        return (
            await scope.ServiceProvider.GetRequiredService<IOrderStore>().FindByIdAsync("order-1", TestContext.Current.CancellationToken),
            await scope.ServiceProvider.GetRequiredService<IOrderReturnStore>().FindByIdAsync("return-1", TestContext.Current.CancellationToken),
            [.. await scope.ServiceProvider.GetRequiredService<IPaymentRefundStore>().GetByOriginalTransactionAsync("pi_1", TestContext.Current.CancellationToken)]);
    }

    private ServiceProvider BuildServices()
    {
        var checkout = new CheckoutSession { SessionId = "session-1", Currency = "USD", ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = "order-1" };
        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(checkout);
        sessions.Setup(store => store.GetManyAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync([checkout]);

        _balances.Setup(ledger => ledger.GetRedeemedAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var services = new ServiceCollection();

        services.AddScoped<ISession>(_ => _store.CreateSession());
        services.AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == _now));
        services.AddSingleton<IDistributedLock, FakeDistributedLock>();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddSingleton(HtmlEncoder.Default);
        services.AddSingleton(Mock.Of<ISiteService>());

        services.AddSingleton(sessions.Object);
        services.AddSingleton(_balances.Object);
        services.AddSingleton(Mock.Of<ICheckoutEngine>());
        services.AddSingleton(Mock.Of<ICheckoutPaymentProviderResolver>());
        services.AddSingleton<ICheckoutPaymentRefundProviderResolver>(new CheckoutPaymentRefundProviderResolver([_provider], NullLogger<CheckoutPaymentRefundProviderResolver>.Instance));
        services.AddSingleton(Enumerable.Empty<ITaxRefundCalculator>());
        services.AddSingleton<IPaymentAttemptStore>(new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            ItemId = "attempt-1",
            SessionId = "session-1",
            State = PaymentAttemptState.Succeeded,
            TransactionId = "pi_1",
            ProviderKey = "test",
            ConfirmedAmount = 100m,
            Currency = "USD",
            CreatedUtc = _now,
        }));
        services.AddScoped<IPaymentRefundStore, PaymentRefundStore>();
        services.AddScoped<ICheckoutRefundService, DefaultCheckoutRefundService>();
        services.AddScoped<IPaymentRefundHandler, OrderRefundRecorder>();

        services.AddScoped<IOrderStore, OrderStore>();
        services.AddScoped<IOrderReturnStore, OrderReturnStore>();
        services.AddSingleton<INumberSequence, InMemoryNumberSequence>();
        services.AddSingleton<ITimelineService>(_timeline);
        services.AddSingleton<IOrderEventHandler>(_editor);
        services.AddScoped<IOrderService, OrderService>();
        services.AddSingleton<OrderOperationScope>();
        services.AddScoped<OrderConfirmationSender>(_ => null);
        services.AddScoped(provider => ActivatorUtilities.CreateInstance<OrderReturnEmailSender>(provider, Mock.Of<ICommerceEmailSender>(), Mock.Of<IOrderLinkService>()));
        services.AddScoped(provider => new OrderOperationsService(
            provider.GetRequiredService<IOrderStore>(),
            provider.GetRequiredService<IOrderService>(),
            provider.GetRequiredService<OrderOperationScope>(),
            confirmationSender: null,
            provider.GetRequiredService<ICheckoutEngine>(),
            provider.GetRequiredService<ICheckoutTenderLedger>(),
            provider.GetRequiredService<ICheckoutRefundService>(),
            new OrderPayments(
                provider.GetRequiredService<IPaymentAttemptStore>(),
                provider.GetRequiredService<IPaymentRefundStore>(),
                provider.GetRequiredService<ICheckoutPaymentProviderResolver>(),
                new CrestApps.OrchardCore.Tests.Checkout.Fakes.InMemoryCheckoutSessionStore()),
            provider.GetRequiredService<IDistributedLock>(),
            provider.GetRequiredService<ISession>(),
            provider.GetRequiredService<IClock>(),
            provider,
            NullLogger<OrderOperationsService>.Instance,
            provider.GetRequiredService<IStringLocalizer<OrderOperationsService>>()));
        services.AddScoped<OrderReturnService>();

        return services.BuildServiceProvider();
    }

    // Something else that happens while a refund is being recorded on its order.
    private sealed class EditingHandler : OrderEventHandlerBase
    {
        public Func<Task> EditOnce { get; set; }

        public override async Task RefundedAsync(OrderRefundedContext context, CancellationToken cancellationToken = default)
        {
            var edit = EditOnce;
            EditOnce = null;

            if (edit is not null)
            {
                await edit();
            }
        }
    }
}
