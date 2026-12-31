using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Orders.AI;

/// <summary>
/// A tool first writes what the message's earlier tools did, and the session then forgets what it read. The order is read after
/// that, so what a buyer or a colleague changed meanwhile is seen, and a change made later is a conflict rather than overwritten.
/// </summary>
public sealed class OrderToolsReadAfterCommitTests
{
    [Theory]
    [InlineData(SendOrderInvoiceTool.TheName, OrderStatus.Draft, OrderStatus.Paid, "only an unpaid order's invoice can be sent")]
    [InlineData(SaveDraftOrderTool.TheName, OrderStatus.Draft, OrderStatus.Paid, "or the buyer has started paying it, so it can't be changed here")]
    [InlineData(CancelOrderTool.TheName, OrderStatus.Paid, OrderStatus.Canceled, "is canceled already")]
    [InlineData(ResendOrderConfirmationTool.TheName, OrderStatus.Paid, OrderStatus.Canceled, "is not paid, so it has no confirmation to send")]
    [InlineData(RefundOrderTool.TheName, OrderStatus.Paid, OrderStatus.Paid, "give the amount in EUR")]
    public async Task AnOrderChangedWhileEarlierWorkIsWritten_IsLeftAsItIs(string tool, OrderStatus before, OrderStatus after, string expected)
    {
        // Arrange
        var changed = OrderCurrencyFixture.NewOrder(after);
        changed.Currency = "EUR";

        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(OrderCurrencyFixture.NewOrder(before));

        var session = new Mock<YesSqlSession>();
        session
            .Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(changed))
            .Returns(Task.CompletedTask);

        var services = AgentToolTestContext.CreateServices(signedIn: true);
        services.AddSingleton(orders.Object);
        services.AddSingleton(session.Object);
        services.AddSingleton<OrdersToolScope>();

        AIFunction[] tools = [new SendOrderInvoiceTool(), new SaveDraftOrderTool(), new CancelOrderTool(), new ResendOrderConfirmationTool(), new RefundOrderTool()];
        var arguments = new Dictionary<string, object> { ["orderId"] = "order-1" };

        if (tool == RefundOrderTool.TheName)
        {
            arguments["amount"] = 5m;
            arguments["currency"] = "USD";
            arguments["idempotencyKey"] = "refund-1";
        }

        // Act
        var answer = await AgentToolTestContext.InvokeAsync(tools.Single(function => function.Name == tool), services.BuildServiceProvider(), arguments);

        // Assert
        Assert.Contains(expected, answer, StringComparison.Ordinal);
        orders.Verify(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>()), Times.Once);
        orders.Verify(store => store.UpdateAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
