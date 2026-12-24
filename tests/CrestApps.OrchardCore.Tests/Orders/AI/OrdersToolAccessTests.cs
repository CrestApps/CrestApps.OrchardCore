using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Orders.AI;

/// <summary>
/// Who may call the tool that explains why an order is stuck: whoever manages orders, and payments and refunds too when
/// the answer holds the payment ledger.
/// </summary>
public sealed class OrdersToolAccessTests
{
    [Fact]
    public async Task DiagnosingAnOrder_NeedsToManageOrdersAndPayments_WhenTheAnswerHoldsTheLedger()
    {
        // Arrange
        using var services = CreateServices(withLedger: true);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(DiagnoseOrderTool.TheName, services, Arguments());

        // Assert
        Assert.True(decision.IsAllowed);
        AssertChecked(services, ("ManageOrders", null), ("ManageRefunds", null));
    }

    [Fact]
    public async Task DiagnosingAnOrder_IsRefused_WithoutThePermissionToManagePayments_WhenTheAnswerHoldsTheLedger()
    {
        // Arrange
        using var services = CreateServices(withLedger: true, (permission, _) => permission.Name == "ManageOrders");

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(DiagnoseOrderTool.TheName, services, Arguments());

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Contains("manage payments and refunds", decision.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DiagnosingAnOrder_NeedsOnlyToManageOrders_WithoutTheLedger()
    {
        // Arrange
        using var services = CreateServices(withLedger: false, (permission, _) => permission.Name == "ManageOrders");

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(DiagnoseOrderTool.TheName, services, Arguments());

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DiagnosingAnOrder_IsRefused_WithoutThePermissionToManageOrders(bool withLedger)
    {
        // Arrange
        using var services = CreateServices(withLedger, (permission, _) => permission.Name == "ManageRefunds");

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(DiagnoseOrderTool.TheName, services, Arguments());

        // Assert
        Assert.False(decision.IsAllowed);
    }

    private static Dictionary<string, object> Arguments()
        => new() { ["orderId"] = "order-1" };

    private static void AssertChecked(IServiceProvider services, params (string Permission, object Resource)[] expected)
        => Assert.Equal(expected, services.GetRequiredService<FakeAuthorizationService>().Checks.ToArray());

    private static ServiceProvider CreateServices(bool withLedger, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);

        if (withLedger)
        {
            services.AddSingleton(Mock.Of<IPaymentAttemptStore>());
            services.AddSingleton(Mock.Of<IPaymentRefundStore>());
            services.AddSingleton(Mock.Of<IPaymentIssueStore>());
        }

        return services.BuildServiceProvider();
    }
}
