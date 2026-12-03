using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Orders.ViewModels;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// The query of Commerce › Orders and its export, which moved from <c>OrdersAdminController</c> into
/// <see cref="OrderListQuery"/>. These pin what the list did before the move: the store's list is searched and filtered
/// by status and a known channel, placed (paid or awaiting payment) by default; a customer's own orders are their paid
/// and awaiting-payment ones, never searched or filtered.
/// </summary>
public sealed class OrderListQueryTests
{
    /// <summary>
    /// Each status filter of the store's list asks for the statuses it did before.
    /// </summary>
    [Theory]
    [InlineData(OrderStatusFilter.Placed, new[] { OrderStatus.Paid, OrderStatus.AwaitingPayment })]
    [InlineData(OrderStatusFilter.Paid, new[] { OrderStatus.Paid })]
    [InlineData(OrderStatusFilter.AwaitingPayment, new[] { OrderStatus.AwaitingPayment })]
    [InlineData(OrderStatusFilter.Canceled, new[] { OrderStatus.Canceled })]
    [InlineData(OrderStatusFilter.Drafts, new[] { OrderStatus.Draft })]
    [InlineData(OrderStatusFilter.All, new OrderStatus[0])]
    public void Build_ForTheStore_AsksForTheStatusesOfTheFilter(OrderStatusFilter status, OrderStatus[] expected)
    {
        // Act
        var query = OrderListQuery.Build(status, null, null, null);

        // Assert
        Assert.Equal(expected, query.Statuses);
    }

    /// <summary>
    /// The store's list keeps its search and a known channel; an unknown channel is every channel.
    /// </summary>
    [Theory]
    [InlineData(OrderChannels.Online, OrderChannels.Online)]
    [InlineData(OrderChannels.PointOfSale, OrderChannels.PointOfSale)]
    [InlineData(OrderChannels.Draft, OrderChannels.Draft)]
    [InlineData(OrderChannels.Agent, OrderChannels.Agent)]
    [InlineData("phone", null)]
    [InlineData(null, null)]
    public void Build_ForTheStore_KeepsTheSearchAndAKnownChannel(string channel, string expected)
    {
        // Act
        var query = OrderListQuery.Build(OrderStatusFilter.Placed, channel, "1001", null);

        // Assert
        Assert.Null(query.UserId);
        Assert.Equal("1001", query.Search);
        Assert.Equal(expected, query.Channel);
    }

    /// <summary>
    /// A customer's own orders are their paid and awaiting-payment ones, whatever the search, channel or status asked.
    /// </summary>
    [Fact]
    public void Build_ForACustomer_ListsTheirPaidAndAwaitingPaymentOrdersOnly()
    {
        // Act
        var query = OrderListQuery.Build(OrderStatusFilter.All, OrderChannels.Online, "someone@example.com", "user-1");

        // Assert
        Assert.Equal("user-1", query.UserId);
        Assert.Null(query.Search);
        Assert.Null(query.Channel);
        Assert.Equal([OrderStatus.Paid, OrderStatus.AwaitingPayment], query.Statuses);
    }
}
