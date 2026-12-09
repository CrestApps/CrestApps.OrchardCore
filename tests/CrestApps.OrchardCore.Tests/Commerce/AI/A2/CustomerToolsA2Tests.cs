using CrestApps.OrchardCore.Inventory.AI;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Memberships.AI;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Memberships.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Shipping.AI;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Subscriptions.AI;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Commerce.AI.A2;

/// <summary>
/// The signed-in customer's own tools of commerce group A2 (issue #1412, M6, M7) and <c>exportStockLevels</c> (M9): each
/// acts only for the caller's user id, reads someone else's record exactly as a missing one, and never returns what the
/// customer's page doesn't show (provider ids, the site's administrator password, staff shipment details).
/// </summary>
public sealed class CustomerToolsA2Tests
{
    private const string OtherUserId = "user-2";

    private static readonly DateTime _now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IOrderStore> _orders = new();
    private readonly Mock<IShipmentStore> _shipments = new();
    private readonly Mock<IMembershipStore> _memberships = new();
    private readonly Mock<ISubscriptionManager> _subscriptions = new();
    private readonly Mock<ISubscriptionLifecycleService> _lifecycle = new();
    private readonly Mock<IStockItemStore> _stockItems = new();
    private readonly InMemoryTenantProvisioningJobStore _jobs = new();

    public static TheoryData<string> ToolNames => new()
    {
        GetMyOrderShipmentsTool.TheName,
        ListMyMembershipsTool.TheName,
        ListMySubscriptionsTool.TheName,
        CancelMySubscriptionTool.TheName,
        ListMySitesTool.TheName,
        ExportStockLevelsTool.TheName,
    };

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName)
    {
        // Act
        var result = await InvokeAsync(toolName, Build(signedIn: false), Arguments(toolName));

        // Assert
        Assert.Equal("You are not allowed to use this function.", result);
        Assert.Empty(_orders.Invocations);
        Assert.Empty(_memberships.Invocations);
        Assert.Empty(_subscriptions.Invocations);
        Assert.Empty(_stockItems.Invocations);
    }

    [Theory]
    [InlineData(ListMySubscriptionsTool.TheName, "ManageOwnSubscriptions")]
    [InlineData(CancelMySubscriptionTool.TheName, "ManageOwnSubscriptions")]
    [InlineData(ListMySitesTool.TheName, "ManageOwnSubscriptions")]
    [InlineData(ExportStockLevelsTool.TheName, "ViewInventory")]
    public async Task Tool_RefusesACallerWithoutThePagesPermission(string toolName, string permission)
    {
        // Arrange
        var services = Build(authorize: (asked, _) => asked.Name != permission);

        // Act
        var result = await InvokeAsync(toolName, services, Arguments(toolName));

        // Assert
        Assert.Equal("You are not allowed to use this function.", result);
        Assert.Equal(permission, Assert.Single(services.GetRequiredService<FakeAuthorizationService>().Checks).Permission);
        Assert.Empty(_subscriptions.Invocations);
        Assert.Empty(_lifecycle.Invocations);
    }

    [Fact]
    public async Task GetMyOrderShipments_ShowsWhatLeft_WithTracking_AndNoStaffDetails()
    {
        // Arrange
        _orders.Setup(store => store.FindByNumberAsync("1001", It.IsAny<CancellationToken>())).ReturnsAsync(Order("order-1", AgentToolTestContext.UserId));
        _shipments.Setup(store => store.ListByOrderAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new Shipment
            {
                ItemId = "shipment-1",
                Number = 1,
                Status = ShipmentStatus.Shipped,
                Carrier = "UPS",
                TrackingNumber = "1Z999",
                TrackingUrl = "https://track.example.test/1Z999",
                Note = "Fragile, packed by Sam",
                LabelUrl = "https://labels.example.test/label-1.pdf",
                LabelCost = 9.5m,
                ShippedUtc = _now,
                Lines = [new ShipmentLine { LineId = "line-1", Title = "Mug", Quantity = 2 }],
            },
            new Shipment { ItemId = "shipment-2", Number = 2, Status = ShipmentStatus.Pending, Lines = [new ShipmentLine { LineId = "line-2", Title = "Cap", Quantity = 1 }] },
        ]);

        // Act
        var result = await InvokeAsync(GetMyOrderShipmentsTool.TheName, Build(), new() { ["orderNumber"] = "1001" });
        var json = AgentToolTestContext.ReadJson(result);

        // Assert
        var shipment = Assert.Single(json.GetProperty("shipments").EnumerateArray());
        Assert.Equal("UPS", shipment.GetProperty("carrier").GetString());
        Assert.Equal("1Z999", shipment.GetProperty("trackingNumber").GetString());
        Assert.Equal("https://track.example.test/1Z999", shipment.GetProperty("trackingUrl").GetString());
        Assert.Equal("shipped", shipment.GetProperty("status").GetString());
        Assert.DoesNotContain("Fragile", result, StringComparison.Ordinal);
        Assert.DoesNotContain("label", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Cap", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMyOrderShipments_ReadsSomeoneElsesOrderAsNotFound()
    {
        // Arrange
        _orders.Setup(store => store.FindByIdAsync("order-2", It.IsAny<CancellationToken>())).ReturnsAsync(Order("order-2", OtherUserId));

        // Act
        var other = await InvokeAsync(GetMyOrderShipmentsTool.TheName, Build(), new() { ["orderId"] = "order-2" });
        var missing = await InvokeAsync(GetMyOrderShipmentsTool.TheName, Build(), new() { ["orderId"] = "order-9" });

        // Assert
        Assert.Equal("No paid order of yours has the id 'order-2'. Use listMyOrders to find it.", other);
        Assert.Equal("No paid order of yours has the id 'order-9'. Use listMyOrders to find it.", missing);
        Assert.Empty(_shipments.Invocations);
    }

    [Fact]
    public async Task GetMyOrderShipments_NeedsViewOwnOrders()
    {
        // Arrange
        _orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(Order("order-1", AgentToolTestContext.UserId));
        var services = Build(authorize: (asked, _) => asked.Name != "ViewOwnOrders");

        // Act
        var result = await InvokeAsync(GetMyOrderShipmentsTool.TheName, services, new() { ["orderId"] = "order-1" });

        // Assert
        Assert.StartsWith("No paid order of yours", result, StringComparison.Ordinal);
        Assert.Empty(_shipments.Invocations);
    }

    [Fact]
    public async Task ListMyMemberships_ListsOnlyTheCallersOwn_ActiveFirst()
    {
        // Arrange
        _memberships.Setup(store => store.ListByUserAsync(AgentToolTestContext.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new Membership { ItemId = "m-1", Title = "Silver", RoleNames = ["Silver"], Status = MembershipStatus.Expired, StartsUtc = _now.AddYears(-2), EndsUtc = _now.AddYears(-1), CreatedUtc = _now.AddYears(-2) },
            new Membership { ItemId = "m-2", Title = "Gold", RoleNames = ["Gold Member"], Status = MembershipStatus.Active, StartsUtc = _now, CreatedUtc = _now },
        ]);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ListMyMembershipsTool.TheName, Build(), []));

        // Assert
        var items = json.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal("Gold", items[0].GetProperty("membership").GetString());
        Assert.True(items[0].GetProperty("endless").GetBoolean());
        Assert.Equal("expired", items[1].GetProperty("status").GetString());
        _memberships.Verify(store => store.ListByUserAsync(It.Is<string>(id => id != AgentToolTestContext.UserId), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ListMySubscriptions_ListsThePlansAndNextBilling_WithoutTheProvidersIds()
    {
        // Arrange
        _subscriptions.Setup(manager => manager.GetByOwnerAsync(AgentToolTestContext.UserId, It.IsAny<CancellationToken>())).ReturnsAsync([Subscription("sub-1", AgentToolTestContext.UserId)]);

        // Act
        var result = await InvokeAsync(ListMySubscriptionsTool.TheName, Build(), []);
        var json = AgentToolTestContext.ReadJson(result);

        // Assert
        var item = Assert.Single(json.GetProperty("items").EnumerateArray());
        Assert.Equal("Pro plan", item.GetProperty("plan").GetString());
        Assert.Equal(20m, item.GetProperty("total").GetDecimal());
        Assert.NotNull(item.GetProperty("nextBilling").GetString());
        Assert.DoesNotContain("sub_provider", result, StringComparison.Ordinal);
        Assert.DoesNotContain("cus_provider", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancelMySubscription_CancelsTheCallersOwnAtThePeriodEnd_ByDefault()
    {
        // Arrange
        var subscription = Subscription("sub-1", AgentToolTestContext.UserId);
        _subscriptions.Setup(manager => manager.FindByIdAsync("sub-1", It.IsAny<CancellationToken>())).ReturnsAsync(subscription);
        _lifecycle.Setup(service => service.CancelAsync("sub-1", true, CancelMySubscriptionTool.Reason, AgentToolTestContext.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                subscription.Status = SubscriptionStatus.Canceled;
                subscription.CancelAtPeriodEnd = true;

                return subscription;
            });

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(CancelMySubscriptionTool.TheName, Build(), new() { ["subscriptionId"] = "sub-1" }));

        // Assert
        Assert.Equal("canceled", json.GetProperty("status").GetString());
        Assert.False(json.GetProperty("refunded").GetBoolean());
        Assert.Contains("will not renew", json.GetProperty("message").GetString(), StringComparison.Ordinal);
        _lifecycle.Verify(service => service.CancelAsync("sub-1", true, CancelMySubscriptionTool.Reason, AgentToolTestContext.UserId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CancelMySubscription_ReadsSomeoneElsesAsNotFound_AndRefusesAnEndedOne()
    {
        // Arrange
        _subscriptions.Setup(manager => manager.FindByIdAsync("sub-2", It.IsAny<CancellationToken>())).ReturnsAsync(Subscription("sub-2", OtherUserId));
        var ended = Subscription("sub-3", AgentToolTestContext.UserId);
        ended.Status = SubscriptionStatus.Expired;
        _subscriptions.Setup(manager => manager.FindByIdAsync("sub-3", It.IsAny<CancellationToken>())).ReturnsAsync(ended);

        // Act
        var other = await InvokeAsync(CancelMySubscriptionTool.TheName, Build(), new() { ["subscriptionId"] = "sub-2", ["atPeriodEnd"] = false });
        var missing = await InvokeAsync(CancelMySubscriptionTool.TheName, Build(), new() { ["subscriptionId"] = "sub-9" });
        var expired = await InvokeAsync(CancelMySubscriptionTool.TheName, Build(), new() { ["subscriptionId"] = "sub-3" });

        // Assert
        Assert.Equal("Nothing was canceled: you have no subscription with the id 'sub-2'. Use listMySubscriptions to find it.", other);
        Assert.Equal("Nothing was canceled: you have no subscription with the id 'sub-9'. Use listMySubscriptions to find it.", missing);
        Assert.Equal("Nothing was canceled: your subscription 'Pro plan' has already ended.", expired);
        Assert.Empty(_lifecycle.Invocations);
    }

    [Fact]
    public async Task ListMySites_ListsOnlyTheCallersSites_AndNeverTheAdministratorsPassword()
    {
        // Arrange
        await _jobs.CreateAsync(new TenantProvisioningJob
        {
            ItemId = "job-1",
            OwnerId = AgentToolTestContext.UserId,
            TenantName = "acme",
            TenantTitle = "Acme",
            AdminUsername = "acme-admin",
            AdminEmail = "admin@acme.test",
            ProtectedAdminPassword = "protected-secret",
            Status = TenantProvisioningStatus.Succeeded,
            SiteUrl = "https://acme.example.test",
            CreatedUtc = _now,
        }, TestContext.Current.CancellationToken);
        await _jobs.CreateAsync(new TenantProvisioningJob
        {
            ItemId = "job-2",
            OwnerId = AgentToolTestContext.UserId,
            TenantName = "beta",
            Status = TenantProvisioningStatus.Abandoned,
            LastError = "Database timeout at node 3",
            SiteUrl = "https://beta.example.test",
            CreatedUtc = _now.AddDays(-1),
        }, TestContext.Current.CancellationToken);
        await _jobs.CreateAsync(new TenantProvisioningJob { ItemId = "job-3", OwnerId = OtherUserId, TenantName = "other", Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now }, TestContext.Current.CancellationToken);

        // Act
        var result = await InvokeAsync(ListMySitesTool.TheName, Build(), []);
        var json = AgentToolTestContext.ReadJson(result);

        // Assert
        var items = json.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, items.Length);
        Assert.Equal("ready", items[0].GetProperty("status").GetString());
        Assert.Equal("https://acme.example.test", items[0].GetProperty("url").GetString());
        Assert.Equal("needsHelp", items[1].GetProperty("status").GetString());
        Assert.False(items[1].TryGetProperty("url", out _));
        Assert.DoesNotContain("protected-secret", result, StringComparison.Ordinal);
        Assert.DoesNotContain("acme-admin", result, StringComparison.Ordinal);
        Assert.DoesNotContain("admin@acme.test", result, StringComparison.Ordinal);
        Assert.DoesNotContain("Database timeout", result, StringComparison.Ordinal);
        Assert.DoesNotContain("other", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportStockLevels_ReturnsTheInventoryPagesExportLink_AndTheImportColumns()
    {
        // Arrange
        _stockItems.Setup(store => store.PageAsync(It.IsAny<StockItemQuery>(), 0, 1, It.IsAny<CancellationToken>())).ReturnsAsync((12, Array.Empty<StockItem>()));

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ExportStockLevelsTool.TheName, Build(), []));

        // Assert
        Assert.Equal("/Admin/inventory/export", json.GetProperty("downloadUrl").GetString());
        Assert.Equal(12, json.GetProperty("items").GetInt32());
        Assert.Contains("OnHand", json.GetProperty("columns").EnumerateArray().Select(column => column.GetString()));
        Assert.Contains("Sku", json.GetProperty("columns").EnumerateArray().Select(column => column.GetString()));
    }

    private static Order Order(string id, string userId)
        => new() { ItemId = id, OrderNumber = "1001", UserId = userId, Status = OrderStatus.Paid };

    private static Subscription Subscription(string id, string ownerId)
        => new()
        {
            ItemId = id,
            OwnerId = ownerId,
            Title = "Pro plan",
            Status = SubscriptionStatus.Active,
            Amount = 18m,
            TaxAmount = 2m,
            Currency = "USD",
            BillingDuration = 1,
            ProviderKey = "Stripe",
            ProviderSubscriptionId = "sub_provider_123",
            ProviderCustomerId = "cus_provider_456",
            CurrentPeriodStartUtc = _now.AddDays(-10),
            CurrentPeriodEndUtc = _now.AddDays(20),
            NextBillingUtc = _now.AddDays(20),
            CreatedUtc = _now.AddDays(-40),
        };

    private static Dictionary<string, object> Arguments(string toolName)
        => toolName switch
        {
            GetMyOrderShipmentsTool.TheName => new() { ["orderId"] = "order-1" },
            CancelMySubscriptionTool.TheName => new() { ["subscriptionId"] = "sub-1" },
            _ => [],
        };

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        services.AddSingleton(clock.Object);
        services.AddSingleton(_orders.Object);
        services.AddSingleton(_shipments.Object);
        services.AddSingleton<BuyerShipmentService>();
        services.AddSingleton(_memberships.Object);
        services.AddSingleton(_subscriptions.Object);
        services.AddSingleton(_lifecycle.Object);
        services.AddSingleton<CustomerSubscriptionService>();
        services.AddSingleton<ITenantProvisioningJobStore>(_jobs);
        services.AddSingleton(_stockItems.Object);
        services.AddSingleton(Mock.Of<YesSqlSession>());
        services.AddSingleton<LinkGenerator>(new TemplateLinkGenerator((name, _) => name == ExportStockLevelsTool.ExportRouteName ? "/Admin/inventory/export" : null));

        return services.BuildServiceProvider();
    }

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            GetMyOrderShipmentsTool.TheName => new GetMyOrderShipmentsTool(),
            ListMyMembershipsTool.TheName => new ListMyMembershipsTool(),
            ListMySubscriptionsTool.TheName => new ListMySubscriptionsTool(),
            CancelMySubscriptionTool.TheName => new CancelMySubscriptionTool(),
            ListMySitesTool.TheName => new ListMySitesTool(),
            _ => new ExportStockLevelsTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }
}
