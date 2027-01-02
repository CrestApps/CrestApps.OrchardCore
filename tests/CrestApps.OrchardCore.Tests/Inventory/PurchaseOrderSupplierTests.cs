using CrestApps.OrchardCore.Core.AdminLists;
using CrestApps.OrchardCore.Inventory;
using CrestApps.OrchardCore.Inventory.Controllers;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Inventory.ViewModels;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// A purchase order names its supplier as an account with a supplier part (WP12-T02, plan M16): the account fills in
/// the supplier's name, order e-mail and lead time, and an account that isn't a supplier is refused.
/// </summary>
public sealed class PurchaseOrderSupplierTests
{
    // Monday 16 November 2026, noon in New York.
    private static readonly DateTime _now = new(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IPurchaseOrderStore> _orders = new();
    private readonly Mock<ISupplierDirectory> _suppliers = new();

    public PurchaseOrderSupplierTests()
    {
        _orders.Setup(store => store.ListSuppliersAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _suppliers.Setup(directory => directory.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _suppliers.Setup(directory => directory.FindAsync("acc-northwind", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SupplierInfo("acc-northwind", "Northwind Traders", "NW", "orders@northwind.example", 5, "USD"));
    }

    [Fact]
    public async Task PurchaseOrder_SupplierIsAccount()
    {
        // Arrange
        var controller = CreateController();

        // Act
        var result = await controller.CreatePost(new PurchaseOrderEditViewModel { SupplierAccountId = "acc-northwind", LocationId = "main", Currency = "USD" });

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        _orders.Verify(store => store.CreateAsync(It.Is<PurchaseOrder>(order =>
            order.SupplierAccountId == "acc-northwind" &&
            order.Supplier == "Northwind Traders" &&
            order.SupplierEmail == "orders@northwind.example" &&
            order.ExpectedUtc == new DateTime(2026, 11, 21, 12, 0, 0, DateTimeKind.Utc)), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PurchaseOrder_AccountThatIsNotASupplier_IsRefused()
    {
        // Arrange
        var controller = CreateController();

        // Act
        var result = await controller.CreatePost(new PurchaseOrderEditViewModel { SupplierAccountId = "acc-customer", Supplier = "Contoso", LocationId = "main" });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey(nameof(PurchaseOrderEditViewModel.SupplierAccountId)));
        _orders.Verify(store => store.CreateAsync(It.IsAny<PurchaseOrder>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PurchaseOrder_WithoutAccounts_KeepsTheSupplierAsText()
    {
        // Arrange: no supplier directory, as when the Accounts feature is off.
        var controller = CreateController(withSuppliers: false);

        // Act
        await controller.CreatePost(new PurchaseOrderEditViewModel { Supplier = "Acme Supply", LocationId = "main" });

        // Assert
        _orders.Verify(store => store.CreateAsync(It.Is<PurchaseOrder>(order => order.Supplier == "Acme Supply" && order.SupplierAccountId == null), It.IsAny<CancellationToken>()), Times.Once);
    }

    private PurchaseOrdersAdminController CreateController(bool withSuppliers = true)
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        var locations = new Mock<IInventoryLocationService>();
        locations.Setup(service => service.GetLocationsAsync()).ReturnsAsync([new InventoryLocation { LocationId = "main", Name = "Main warehouse" }]);

        var currencies = new Mock<IProductCurrencyProvider>();
        currencies.Setup(provider => provider.GetCurrenciesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var editor = new PurchaseOrderEditor(
            _orders.Object,
            Mock.Of<IStockItemStore>(),
            locations.Object,
            currencies.Object,
            Mock.Of<ISiteService>(),
            new InMemoryNumberSequence(),
            clock.Object,
            new PassThroughStringLocalizer<PurchaseOrderEditor>(),
            withSuppliers ? _suppliers.Object : null);

        // The services the form and delete actions do not use are passed as null.
        return new PurchaseOrdersAdminController(
            _orders.Object,
            editor,
            receiver: null,
            new PurchaseOrderOrdering(_orders.Object, [], clock.Object),
            TestSecurity.Granting(InventoryPermissions.ManageInventory),
            lists: null,
            new ModelEditor<PurchaseOrderEditViewModel>(Mock.Of<IDisplayManager<PurchaseOrderEditViewModel>>(), Mock.Of<IUpdateModelAccessor>()),
            new RecordingNotifier(),
            Mock.Of<YesSqlSession>(),
            new PassThroughStringLocalizer<PurchaseOrdersAdminController>(),
            new EchoHtmlLocalizer<PurchaseOrdersAdminController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("buyer") } },
            Url = Mock.Of<IUrlHelper>(),
        };
    }
}
