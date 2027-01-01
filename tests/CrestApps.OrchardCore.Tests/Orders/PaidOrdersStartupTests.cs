using CrestApps.OrchardCore.Orders.BackgroundTasks;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Transactions;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.Modules;
using Startup = CrestApps.OrchardCore.Orders.Startup;
using TransactionsStartup = CrestApps.OrchardCore.Orders.TransactionsStartup;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// Issue 1798, item 12: the sweep reads what orders owe from the Transactions feature, which Orders works without. A store
/// that doesn't have it on must not get a task that fails on every run.
/// </summary>
public sealed class PaidOrdersStartupTests
{
    [Fact]
    public void TheSweep_IsRegisteredOnlyWithTheTransactionsFeature()
    {
        // Arrange
        var orders = new ServiceCollection();
        var withTransactions = new ServiceCollection();

        // Act
        new Startup().ConfigureServices(orders);
        new TransactionsStartup().ConfigureServices(withTransactions);

        // Assert
        Assert.DoesNotContain(orders, IsSweep);
        Assert.Equal(2, withTransactions.Count(IsSweep));

        var required = Assert.Single(typeof(TransactionsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>());
        Assert.Equal([TransactionsConstants.Features.Area], required.RequiredFeatureNames);
    }

    private static bool IsSweep(ServiceDescriptor service)
        => service.ServiceType == typeof(OrderSettlementSweeper) ||
            (service.ServiceType == typeof(IBackgroundTask) && service.ImplementationType == typeof(PaidOrdersBackgroundTask));
}
