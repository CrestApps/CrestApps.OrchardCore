using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Migrations;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// The upgrade steps give the orders stored without a currency the one on record, and their returns the order's. They read every
/// order a page at a time, and can be run again. <see cref="OrderCurrencyServiceTests"/> covers which currency that is.
/// </summary>
public sealed class OrderCurrencyStepTests
{
    private const string ProductCurrency = OrderCurrencyFixture.ProductCurrency;
    private const string PaidCurrency = "USD";

    private readonly OrderCurrencyFixture _fixture = new();
    private readonly ResumableSteps _steps = new(new Doubles.InMemoryDocumentManager<ResumableStepsDocument>());

    [Theory]
    [InlineData(null, ProductCurrency)]
    [InlineData("GBP", null)]
    public async Task AnOrderAnotherModuleMadeADocumentFor_InAnotherCurrency_IsLeftAlone(string documentCurrency, string expected)
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        _fixture.DocumentCurrency = documentCurrency;
        await SaveAsync(harness, NewOrder("order-1"));

        // Act
        var done = await RunAsync(harness, new ResumableStepContext());

        // Assert
        Assert.True(done);
        Assert.Equal(expected, (await FindAsync(harness, "order-1")).Currency);
    }

    [Fact]
    public async Task EveryOrderIsRead_PageByPage_AndOneWithACurrencyIsLeftAsItIs()
    {
        // Arrange: five orders read two at a time, one of them with a currency.
        await using var harness = await CreateHarnessAsync();

        for (var number = 1; number <= 5; number++)
        {
            var order = NewOrder($"order-{number}");
            order.Currency = number == 3 ? "GBP" : null;

            await SaveAsync(harness, order);
        }

        var context = new ResumableStepContext();

        // Act
        var done = await RunAsync(harness, context, pageSize: 2);
        var again = await RunAsync(harness, context, pageSize: 2);

        // Assert
        Assert.True(done);
        Assert.True(again);

        var currencies = new List<string>();

        for (var number = 1; number <= 5; number++)
        {
            currencies.Add((await FindAsync(harness, $"order-{number}")).Currency);
        }

        Assert.Equal([ProductCurrency, ProductCurrency, "GBP", ProductCurrency, ProductCurrency], currencies);
        Assert.Equal(4, _fixture.Timeline.Entries.Count);
    }

    /// <summary>
    /// The returns have a step of their own feature, which waits for the orders'.
    /// </summary>
    [Fact]
    public async Task TheReturnsOfTheOrders_GetTheirCurrency_OnceTheOrdersHaveTheirs()
    {
        // Arrange: three returns read two at a time, one of them with a currency.
        await using var harness = await CreateHarnessAsync();
        await _fixture.AddPaymentAsync(PaidCurrency);
        await SaveAsync(harness, NewOrder("order-1", OrderStatus.Paid));

        for (var number = 1; number <= 3; number++)
        {
            var orderReturn = new OrderReturn { ItemId = $"return-{number}", Number = $"R-{number}", OrderId = "order-1", Currency = number == 2 ? "GBP" : null };
            await harness.RunAsync(services => services.GetRequiredService<IOrderReturnStore>().CreateAsync(orderReturn).AsTask());
        }

        var context = new ResumableStepContext();
        await _steps.RequestAsync(OrderCurrencyStep.StepName);

        // Act
        var whilePending = await RunReturnsAsync(harness, context);
        await harness.RunAsync(services => _steps.RunPendingAsync([services.GetRequiredService<OrderCurrencyStep>()], NullLogger.Instance, TestContext.Current.CancellationToken));

        // A return that was given its currency is read once more, from its new index row.
        var runs = 1;

        while (!await RunReturnsAsync(harness, context) && runs < 10)
        {
            runs++;
        }

        // Assert
        Assert.False(whilePending);
        Assert.Equal(3, runs);

        var currencies = await harness.RunAsync(async services => (await services.GetRequiredService<IOrderReturnStore>().ListByOrderAsync("order-1", TestContext.Current.CancellationToken)).OrderBy(orderReturn => orderReturn.Number).Select(orderReturn => orderReturn.Currency).ToArray(), commit: false);
        Assert.Equal([PaidCurrency, "GBP", PaidCurrency], currencies);
    }

    /// <summary>
    /// The step writes the whole order, so one its payment saved after the step read it must not be put back unpaid.
    /// </summary>
    [Fact]
    public async Task AnOrderSavedWhileTheStepRuns_IsNotPutBack_AndIsReadAgain()
    {
        // Arrange: the order is paid in another scope while the step looks its product up.
        await using var harness = await CreateHarnessAsync();
        await SaveAsync(harness, NewOrder("order-1", OrderStatus.AwaitingPayment));

        var product = await _fixture.ContentManager.Object.GetVersionAsync("blanket-v1");
        var paid = false;
        _fixture.ContentManager
            .Setup(manager => manager.GetVersionAsync("blanket-v1"))
            .Returns(async () =>
            {
                if (!paid)
                {
                    paid = true;
                    await _fixture.AddPaymentAsync(ProductCurrency);

                    await harness.RunAsync(async services =>
                    {
                        var order = await services.GetRequiredService<IOrderStore>().FindByIdAsync("order-1");
                        order.Status = OrderStatus.Paid;
                        order.PaidUtc = CalendarTestHarness.Now;
                        await services.GetRequiredService<IOrderStore>().UpdateAsync(order);
                    });
                }

                return product;
            });

        var context = new ResumableStepContext();

        // Act
        await Assert.ThrowsAsync<ConcurrencyException>(() => RunAsync(harness, context));

        // Assert: the payment is kept, and the next run gives the order its currency.
        Assert.Null(context.Cursor);
        Assert.Equal((OrderStatus.Paid, null), Describe(await FindAsync(harness, "order-1")));

        await RunAsync(harness, context);

        Assert.Equal((OrderStatus.Paid, ProductCurrency), Describe(await FindAsync(harness, "order-1")));
    }

    [Fact]
    public async Task UpdatingFromTheVersionBefore_AsksForTheSteps()
    {
        // Act
        var orders = await new OrderMigrations(_steps).UpdateFrom6Async();
        var returns = await new OrderReturnMigrations(_steps).UpdateFrom2Async();

        // Assert
        Assert.Equal((7, 3), (orders, returns));
        Assert.True(await _steps.IsPendingAsync(OrderCurrencyStep.StepName));
        Assert.True(await _steps.IsPendingAsync(OrderReturnCurrencyStep.StepName));
    }

    private static (OrderStatus Status, string Currency) Describe(Order order)
        => (order.Status, order.Currency);

    private static Order NewOrder(string itemId, OrderStatus status = OrderStatus.Draft)
        => OrderCurrencyFixture.NewOrder(status, itemId: itemId);

    private static Task SaveAsync(CalendarTestHarness harness, Order order)
        => harness.RunAsync(services => services.GetRequiredService<IOrderStore>().CreateAsync(order).AsTask());

    private static Task<Order> FindAsync(CalendarTestHarness harness, string itemId)
        => harness.RunAsync(services => services.GetRequiredService<IOrderStore>().FindByIdAsync(itemId).AsTask(), commit: false);

    private static Task<bool> RunAsync(CalendarTestHarness harness, ResumableStepContext context, int pageSize = 100)
        => harness.RunAsync(services =>
        {
            var step = services.GetRequiredService<OrderCurrencyStep>();
            step.PageSize = pageSize;

            return step.RunAsync(context, TestContext.Current.CancellationToken);
        });

    private static Task<bool> RunReturnsAsync(CalendarTestHarness harness, ResumableStepContext context)
        => harness.RunAsync(services =>
        {
            var step = services.GetRequiredService<OrderReturnCurrencyStep>();
            step.PageSize = 2;

            return step.RunAsync(context, TestContext.Current.CancellationToken);
        });

    private Task<CalendarTestHarness> CreateHarnessAsync()
    {
        return CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddScoped<IOrderStore>(provider => new OrderStore(provider.GetRequiredService<ISession>()));
                services.AddScoped<IOrderReturnStore, OrderReturnStore>();
                services.AddScoped<OrderCurrencyStep>();
                services.AddScoped<OrderReturnCurrencyStep>();
                services.AddSingleton(_steps);
                services.AddSingleton(_fixture.Create());
            },
            async schemaBuilder =>
            {
                await new OrderMigrations(steps: null) { SchemaBuilder = schemaBuilder }.CreateAsync();
                await new OrderReturnMigrations(steps: null) { SchemaBuilder = schemaBuilder }.CreateAsync();
            },
            [new OrderIndexProvider(), new OrderReturnIndexProvider()],
            [OrderConstants.CollectionName]);
    }
}
