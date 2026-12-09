using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.PointOfSale;
using CrestApps.OrchardCore.PointOfSale.AI;
using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.Services;
using CrestApps.OrchardCore.Receipts;
using CrestApps.OrchardCore.Receipts.Models;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// The till tools work a register as the web register and the till app do: the caller needs Sell at registers and a
/// register they may sell at (its roles); <c>openRegisterShift</c> opens one shift at a time, <c>recordRegisterCashMovement</c>
/// and <c>closeRegisterShift</c> work its open shift in its currency and commit, <c>emailPosReceipt</c> emails a register
/// sale's receipt, and <c>refundPosSale</c> refunds through the order's refund, giving the cash back out of the open drawer.
/// </summary>
public sealed class PointOfSaleTillToolsTests
{
    private static readonly DateTime _now = new(2026, 12, 7, 15, 0, 0, DateTimeKind.Utc);

    private readonly Register _register = new()
    {
        ItemId = "register-1",
        Name = "Downtown till",
        Currency = "USD",
        LocationId = "downtown",
        IsEnabled = true,
    };

    private readonly Order _sale = new()
    {
        ItemId = "order-1",
        OrderNumber = "1001",
        Currency = "USD",
        Status = OrderStatus.Paid,
        RegisterId = "register-1",
        CheckoutSessionId = "checkout-1",
    };

    private readonly List<RegisterShift> _shifts = [];
    private readonly Mock<IRegisterStore> _registers = new();
    private readonly Mock<IRegisterShiftStore> _shiftStore = new();
    private readonly Mock<IOrderStore> _orders = new();
    private readonly Mock<IOrderOperationsService> _operations = new();
    private readonly Mock<ICheckoutTenderLedger> _ledger = new();
    private readonly Mock<ICommerceEmailSender> _emailSender = new();
    private readonly Mock<YesSqlSession> _session = new();

    public PointOfSaleTillToolsTests()
    {
        _sale.Channel = OrderChannels.PointOfSale;

        _registers.Setup(store => store.FindByIdAsync("register-1", It.IsAny<CancellationToken>())).ReturnsAsync(_register);
        _shiftStore.Setup(store => store.FindOpenAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string registerId, CancellationToken _) => _shifts.FirstOrDefault(shift => shift.RegisterId == registerId && shift.Status == RegisterShiftStatus.Open));
        _shiftStore.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => _shifts.FirstOrDefault(shift => shift.ItemId == id));
        _shiftStore.Setup(store => store.CreateAsync(It.IsAny<RegisterShift>(), It.IsAny<CancellationToken>()))
            .Callback((RegisterShift shift, CancellationToken _) => _shifts.Add(shift))
            .Returns(ValueTask.CompletedTask);
        _shiftStore.Setup(store => store.UpdateAsync(It.IsAny<RegisterShift>(), It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);
        _orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(_sale);
        _orders.Setup(store => store.PageAsync(It.IsAny<OrderQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((0, (IReadOnlyList<Order>)[]));
    }

    public static TheoryData<string> ToolNames => new()
    {
        OpenRegisterShiftTool.TheName,
        CloseRegisterShiftTool.TheName,
        RecordRegisterCashMovementTool.TheName,
        EmailPosReceiptTool.TheName,
        RefundPosSaleTool.TheName,
    };

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn_OrMayNotSellAtRegisters(string toolName)
    {
        // Arrange
        OpenShift();

        // Act
        var anonymous = await InvokeAsync(toolName, Build(signedIn: false), Arguments(toolName));
        var refused = await InvokeAsync(toolName, Build(authorize: (permission, _) => permission.Name != PosPermissions.SellAtRegister.Name), Arguments(toolName));

        // Assert
        Assert.Equal(PointOfSaleAIToolBase.NotAllowedMessage, anonymous);
        Assert.Equal(PointOfSaleAIToolBase.NotAllowedMessage, refused);
        Assert.Single(_shifts);
        Assert.Empty(_shifts[0].CashMovements);
        _operations.VerifyNoOtherCalls();
        _emailSender.Verify(sender => sender.SendAsync(It.IsAny<CommerceEmail>(), It.IsAny<Func<CancellationToken, Task<CommerceEmailContent>>>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task OpenRegisterShift_OpensAShift_WithTheFloat_ForTheCaller()
    {
        // Act
        var result = await InvokeAsync(OpenRegisterShiftTool.TheName, Build(), new() { ["registerId"] = "register-1", ["openingFloat"] = 150m });

        // Assert
        var shift = Assert.Single(_shifts);

        Assert.Equal(RegisterShiftStatus.Open, shift.Status);
        Assert.Equal(150m, shift.OpeningFloat);
        Assert.Equal("USD", shift.Currency);
        Assert.Equal(AgentToolTestContext.UserId, shift.OpenedByUserId);
        Assert.Contains("A shift is open", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenRegisterShift_RefusesARegisterWithAnOpenShift_AndOneTheCallerMayNotSellAt()
    {
        // Arrange
        OpenShift();
        _registers.Setup(store => store.FindByIdAsync("register-2", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Register { ItemId = "register-2", Name = "Managers' till", Roles = ["Manager"], IsEnabled = true });
        var services = Build(authorize: (permission, _) => permission.Name != PosPermissions.ManageRegisters.Name);

        // Act
        var open = await InvokeAsync(OpenRegisterShiftTool.TheName, services, new() { ["registerId"] = "register-1" });
        var notMine = await InvokeAsync(OpenRegisterShiftTool.TheName, services, new() { ["registerId"] = "register-2" });

        // Assert
        Assert.Contains("already has an open shift", open, StringComparison.Ordinal);
        Assert.Contains("you may sell at", notMine, StringComparison.Ordinal);
        Assert.Single(_shifts);
    }

    [Fact]
    public async Task RecordRegisterCashMovement_RecordsCashTakenOut_AndCommits()
    {
        // Arrange
        var shift = OpenShift();

        // Act
        var result = await InvokeAsync(RecordRegisterCashMovementTool.TheName, Build(), new() { ["registerId"] = "register-1", ["currency"] = "usd", ["amount"] = -200m, ["reason"] = "Cash drop to the safe" });

        // Assert
        var movement = Assert.Single(shift.CashMovements);

        Assert.Equal(-200m, movement.Amount);
        Assert.Equal("Cash drop to the safe", movement.Reason);
        Assert.Contains("taken out of the drawer", result, StringComparison.Ordinal);
        _session.Verify(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once());
    }

    [Theory]
    [InlineData("EUR", -20, "Cash drop", "in USD")]
    [InlineData("USD", 0, "Cash drop", "put in")]
    [InlineData("USD", 10.005, "Cash drop", "two decimals")]
    [InlineData("USD", 10, null, "reason")]
    public async Task RecordRegisterCashMovement_RefusesWhatTheTillRefuses(string currency, double amount, string reason, string expected)
    {
        // Arrange
        var shift = OpenShift();

        // Act
        var result = await InvokeAsync(RecordRegisterCashMovementTool.TheName, Build(), new() { ["shiftId"] = shift.ItemId, ["currency"] = currency, ["amount"] = (decimal)amount, ["reason"] = reason });

        // Assert
        Assert.StartsWith("Nothing was recorded", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(shift.CashMovements);
    }

    [Fact]
    public async Task CloseRegisterShift_ClosesTheShift_WithTheCountAndNote_AndAsksForApproval()
    {
        // Arrange
        var shift = OpenShift();

        // Act
        var result = await InvokeAsync(CloseRegisterShiftTool.TheName, Build(), new() { ["registerId"] = "register-1", ["currency"] = "USD", ["countedCash"] = 95m, ["note"] = "Five short" });

        // Assert
        Assert.Equal(RegisterShiftStatus.Closed, shift.Status);
        Assert.Equal(95m, shift.CountedCash);
        Assert.Equal(100m, shift.ExpectedCash);
        Assert.Equal("Five short", shift.CloseNote);
        Assert.Equal(AgentToolTestContext.UserId, shift.ClosedByUserId);
        Assert.Contains("short by 5.00 USD", result, StringComparison.Ordinal);
        _session.Verify(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task CloseRegisterShift_RefusesAClosedShift()
    {
        // Arrange
        var shift = OpenShift();
        shift.Status = RegisterShiftStatus.Closed;

        // Act
        var result = await InvokeAsync(CloseRegisterShiftTool.TheName, Build(), new() { ["shiftId"] = shift.ItemId, ["currency"] = "USD", ["countedCash"] = 95m });

        // Assert
        Assert.Contains("already closed", result, StringComparison.Ordinal);
        Assert.Null(shift.CountedCash);
    }

    [Fact]
    public async Task EmailPosReceipt_EmailsTheSalesReceipt_ToTheAddressGiven()
    {
        // Arrange
        CommerceEmail sent = null;
        _emailSender.SetupGet(sender => sender.CanSend).Returns(true);
        _emailSender.Setup(sender => sender.SendAsync(It.IsAny<CommerceEmail>(), It.IsAny<Func<CancellationToken, Task<CommerceEmailContent>>>(), It.IsAny<CancellationToken>()))
            .Callback((CommerceEmail email, Func<CancellationToken, Task<CommerceEmailContent>> _, CancellationToken _) => sent = email)
            .ReturnsAsync(true);

        // Act
        var result = await InvokeAsync(EmailPosReceiptTool.TheName, Build(withReceipts: true), new() { ["orderId"] = "order-1", ["email"] = "buyer@example.com" });

        // Assert
        Assert.Contains("\"sent\":true", result, StringComparison.Ordinal);
        Assert.Equal("buyer@example.com", sent.To);
        Assert.Equal(PosReceipts.EmailKind, sent.Kind);
    }

    [Fact]
    public async Task EmailPosReceipt_WithoutTheReceiptsFeature_SendsNothing()
    {
        // Arrange
        _emailSender.SetupGet(sender => sender.CanSend).Returns(true);

        // Act
        var result = await InvokeAsync(EmailPosReceiptTool.TheName, Build(), new() { ["orderId"] = "order-1", ["email"] = "buyer@example.com" });

        // Assert
        Assert.Contains("turn on Receipts and Email", result, StringComparison.Ordinal);
        _emailSender.Verify(sender => sender.SendAsync(It.IsAny<CommerceEmail>(), It.IsAny<Func<CancellationToken, Task<CommerceEmailContent>>>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task RefundPosSale_RefundsTheSale_AndGivesTheCashBackOutOfTheOpenDrawer()
    {
        // Arrange
        var shift = OpenShift();
        var held = 30m;
        _ledger.Setup(ledger => ledger.GetRedeemedAsync("checkout-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [new CheckoutTenderHold { ProviderKey = PosConstants.CashTenderKey, Amount = 30m, ReturnedAmount = 30m - held }]);
        _operations.Setup(operations => operations.RefundAsync(_sale, 20m, "Wrong size", true, AgentToolTestContext.UserName, false, It.IsAny<CancellationToken>()))
            .Callback(() => held = 10m)
            .ReturnsAsync(new OrderOperationResult { Refunded = 20m });

        // Act
        var result = await InvokeAsync(RefundPosSaleTool.TheName, Build(), new() { ["registerId"] = "register-1", ["orderId"] = "order-1", ["amount"] = 20m, ["currency"] = "USD", ["reason"] = "Wrong size" });

        // Assert
        var movement = Assert.Single(shift.CashMovements);

        Assert.Equal(-20m, movement.Amount);
        Assert.Contains("\"refunded\":20", result, StringComparison.Ordinal);
        Assert.Contains("\"cashBack\":20", result, StringComparison.Ordinal);
        _session.Verify(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task RefundPosSale_RefusesARegisterWithNoOpenShift_AndAnOnlineOrderForSomeoneWhoDoesNotManageOrders()
    {
        // Arrange
        var online = new Order { ItemId = "order-2", OrderNumber = "1002", Currency = "USD", Status = OrderStatus.Paid };
        _orders.Setup(store => store.FindByIdAsync("order-2", It.IsAny<CancellationToken>())).ReturnsAsync(online);
        var services = Build(authorize: (permission, _) => permission.Name != OrderPermissions.ManageOrders.Name);

        // Act
        var noShift = await InvokeAsync(RefundPosSaleTool.TheName, services, new() { ["registerId"] = "register-1", ["orderId"] = "order-1" });
        OpenShift();
        var onlineOrder = await InvokeAsync(RefundPosSaleTool.TheName, services, new() { ["registerId"] = "register-1", ["orderId"] = "order-2" });

        // Assert
        Assert.Contains("has no open shift", noShift, StringComparison.Ordinal);
        Assert.Contains("you may return", onlineOrder, StringComparison.Ordinal);
        _operations.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RefundPosSale_RefusesAnAmountInAnotherCurrency()
    {
        // Arrange
        OpenShift();

        // Act
        var result = await InvokeAsync(RefundPosSaleTool.TheName, Build(), new() { ["registerId"] = "register-1", ["orderId"] = "order-1", ["amount"] = 20m, ["currency"] = "EUR" });

        // Assert
        Assert.Contains("give the amount in USD", result, StringComparison.Ordinal);
        _operations.VerifyNoOtherCalls();
    }

    private RegisterShift OpenShift()
    {
        var shift = new RegisterShift
        {
            ItemId = "shift-1",
            RegisterId = "register-1",
            RegisterName = "Downtown till",
            Currency = "USD",
            Status = RegisterShiftStatus.Open,
            OpeningFloat = 100m,
            OpenedUtc = _now.AddHours(-6),
        };

        _shifts.Add(shift);

        return shift;
    }

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null, bool withReceipts = false)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);
        var locks = new Mock<IDistributedLock>();
        locks.Setup(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((Mock.Of<ILocker>(), true));

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        services.AddLogging();
        services.AddLocalization();
        services.AddSingleton(_registers.Object);
        services.AddSingleton(_shiftStore.Object);
        services.AddSingleton(_orders.Object);
        services.AddSingleton(_operations.Object);
        services.AddSingleton(_ledger.Object);
        services.AddSingleton(_emailSender.Object);
        services.AddSingleton(_session.Object);
        services.AddSingleton(clock.Object);
        services.AddSingleton(provider => new PosShiftService(
            _registers.Object,
            _shiftStore.Object,
            _orders.Object,
            provider.GetRequiredService<IAuthorizationService>(),
            locks.Object,
            _session.Object,
            Mock.Of<ISiteService>(),
            clock.Object,
            []));
        services.AddScoped<PosReceiptService>();
        services.AddScoped<PosReturnService>();

        if (withReceipts)
        {
            var receipts = new Mock<IReceiptService>();
            receipts.Setup(service => service.BuildAsync(It.IsAny<ReceiptRequest>())).ReturnsAsync(new ReceiptDocument());

            var renderer = new Mock<IReceiptHtmlRenderer>();
            renderer.Setup(service => service.RenderAsync(It.IsAny<ReceiptDocument>(), It.IsAny<CancellationToken>())).ReturnsAsync("<p>Receipt 1001</p>");

            services.AddSingleton(receipts.Object);
            services.AddSingleton(renderer.Object);
        }

        return services.BuildServiceProvider();
    }

    private static Dictionary<string, object> Arguments(string toolName)
        => toolName switch
        {
            OpenRegisterShiftTool.TheName => new() { ["registerId"] = "register-1" },
            CloseRegisterShiftTool.TheName => new() { ["registerId"] = "register-1", ["currency"] = "USD", ["countedCash"] = 100m },
            RecordRegisterCashMovementTool.TheName => new() { ["registerId"] = "register-1", ["currency"] = "USD", ["amount"] = 10m, ["reason"] = "Change" },
            EmailPosReceiptTool.TheName => new() { ["orderId"] = "order-1", ["email"] = "buyer@example.com" },
            _ => new() { ["registerId"] = "register-1", ["orderId"] = "order-1" },
        };

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            OpenRegisterShiftTool.TheName => new OpenRegisterShiftTool(),
            CloseRegisterShiftTool.TheName => new CloseRegisterShiftTool(),
            RecordRegisterCashMovementTool.TheName => new RecordRegisterCashMovementTool(),
            EmailPosReceiptTool.TheName => new EmailPosReceiptTool(),
            _ => new RefundPosSaleTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }
}
