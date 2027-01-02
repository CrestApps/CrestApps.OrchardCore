using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Core.AdminLists;
using CrestApps.OrchardCore.Inventory;
using CrestApps.OrchardCore.Inventory.Controllers;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Inventory.ViewModels;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// Commerce › Purchase Orders saves a purchase order only when its form is valid: a missing supplier, a line without a
/// quantity or a field that did not bind shows the form again and saves nothing, and only a draft is deleted, by someone
/// who manages inventory. These tests pin the order the page checks and saves in, as it was before its rules moved to
/// <c>PurchaseOrderRules</c>.
/// </summary>
public sealed class PurchaseOrdersAdminControllerTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);

    private readonly Mock<IPurchaseOrderStore> _orders = new();
    private readonly RecordingNotifier _notifier = new();
    private readonly List<PurchaseOrder> _existing = [];
    private CurrencyDefinition[] _currencies = [];
    private string _storeCurrency;
    private string _documentCurrency;

    public PurchaseOrdersAdminControllerTests()
    {
        _orders.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_existing.FirstOrDefault(order => order.ItemId == id)));
        _orders.Setup(store => store.ListSuppliersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
    }

    /// <summary>
    /// A new purchase order without a supplier shows the form again with the error, and starts no order.
    /// </summary>
    [Fact]
    public async Task CreatePost_WithoutASupplier_ShowsTheFormAgain_AndSavesNothing()
    {
        // Arrange
        var controller = CreateController(InventoryPermissions.ManageInventory);

        // Act
        var result = await controller.CreatePost(new PurchaseOrderEditViewModel { Supplier = "  ", LocationId = "main" });

        // Assert
        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<PurchaseOrderEditViewModel>(view.Model);
        Assert.True(controller.ModelState.ContainsKey(nameof(PurchaseOrderEditViewModel.Supplier)));
        Assert.Empty(_notifier.Entries);
        _orders.Verify(store => store.CreateAsync(It.IsAny<PurchaseOrder>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A new purchase order whose form had a field that did not bind shows the form again, and starts no order.
    /// </summary>
    [Fact]
    public async Task CreatePost_WhenAFieldDidNotBind_ShowsTheFormAgain_AndSavesNothing()
    {
        // Arrange
        var controller = CreateController(InventoryPermissions.ManageInventory);
        controller.ModelState.AddModelError(nameof(PurchaseOrderEditViewModel.ExpectedDate), "The value 'someday' is not valid.");

        // Act
        var result = await controller.CreatePost(new PurchaseOrderEditViewModel { Supplier = "Acme Supply", LocationId = "main" });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey(nameof(PurchaseOrderEditViewModel.ExpectedDate)));
        _orders.Verify(store => store.CreateAsync(It.IsAny<PurchaseOrder>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A valid new purchase order is started once, as a draft.
    /// </summary>
    [Fact]
    public async Task CreatePost_WhenTheFormIsValid_StartsTheDraftOnce()
    {
        // Arrange
        var controller = CreateController(InventoryPermissions.ManageInventory);

        // Act
        var result = await controller.CreatePost(new PurchaseOrderEditViewModel { Supplier = " Acme Supply ", LocationId = "main" });

        // Assert
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(PurchaseOrdersAdminController.Edit), redirect.ActionName);
        _orders.Verify(store => store.CreateAsync(It.Is<PurchaseOrder>(order => order.Supplier == "Acme Supply" && order.Status == PurchaseOrderStatus.Draft), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A draft with a line ordered none of shows the form again with the error, and is not saved.
    /// </summary>
    [Fact]
    public async Task EditPost_WhenALineHasNoQuantity_ShowsTheFormAgain_AndSavesNothing()
    {
        // Arrange
        _existing.Add(Draft());
        var controller = CreateController(InventoryPermissions.ManageInventory);

        // Act
        var result = await controller.EditPost("po-1", new PurchaseOrderEditViewModel
        {
            Supplier = "Acme Supply",
            LocationId = "main",
            Lines = [new PurchaseOrderLineViewModel { LineId = "line-1", Ordered = 0, UnitCost = 2m }],
        });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey(nameof(PurchaseOrderEditViewModel.Lines)));
        _orders.Verify(store => store.UpdateAsync(It.IsAny<PurchaseOrder>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A draft whose form had a field that did not bind shows the form again, and is not saved.
    /// </summary>
    [Fact]
    public async Task EditPost_WhenAFieldDidNotBind_ShowsTheFormAgain_AndSavesNothing()
    {
        // Arrange
        _existing.Add(Draft());
        var controller = CreateController(InventoryPermissions.ManageInventory);
        controller.ModelState.AddModelError($"{nameof(PurchaseOrderEditViewModel.Lines)}[0].{nameof(PurchaseOrderLineViewModel.UnitCost)}", "The value 'cheap' is not valid.");

        // Act
        var result = await controller.EditPost("po-1", new PurchaseOrderEditViewModel
        {
            Supplier = "Acme Supply",
            LocationId = "main",
            Lines = [new PurchaseOrderLineViewModel { LineId = "line-1", Ordered = 4 }],
        });

        // Assert
        Assert.IsType<ViewResult>(result);
        _orders.Verify(store => store.UpdateAsync(It.IsAny<PurchaseOrder>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A valid draft is saved once, with what was entered.
    /// </summary>
    [Fact]
    public async Task EditPost_WhenTheFormIsValid_SavesTheOrderOnce()
    {
        // Arrange
        _existing.Add(Draft());
        var controller = CreateController(InventoryPermissions.ManageInventory);

        // Act
        var result = await controller.EditPost("po-1", new PurchaseOrderEditViewModel
        {
            Supplier = "Acme Supply",
            LocationId = "main",
            Lines = [new PurchaseOrderLineViewModel { LineId = "line-1", Ordered = 4, UnitCost = 2m }],
        });

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        _orders.Verify(store => store.UpdateAsync(It.Is<PurchaseOrder>(order => order.Lines[0].Ordered == 4), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Someone who can only view inventory can't delete a draft.
    /// </summary>
    [Fact]
    public async Task Delete_WithoutManageInventory_IsForbidden_AndDeletesNothing()
    {
        // Arrange
        _existing.Add(Draft());
        var controller = CreateController(InventoryPermissions.ViewInventory);

        // Act
        var result = await controller.Delete("po-1");

        // Assert
        Assert.IsType<ForbidResult>(result);
        _orders.Verify(store => store.DeleteAsync(It.IsAny<PurchaseOrder>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A purchase order sent to a supplier is a record of it: it is not deleted, and the page says to cancel it.
    /// </summary>
    [Fact]
    public async Task Delete_AnOrderedPurchaseOrder_WarnsAndDeletesNothing()
    {
        // Arrange
        var ordered = Draft();
        ordered.Status = PurchaseOrderStatus.Ordered;
        _existing.Add(ordered);
        var controller = CreateController(InventoryPermissions.ManageInventory);

        // Act
        var result = await controller.Delete("po-1");

        // Assert
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(PurchaseOrdersAdminController.Edit), redirect.ActionName);
        Assert.Equal(NotifyType.Warning, Assert.Single(_notifier.Entries).Type);
        _orders.Verify(store => store.DeleteAsync(It.IsAny<PurchaseOrder>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A draft is deleted once by someone who manages inventory.
    /// </summary>
    [Fact]
    public async Task Delete_ADraft_DeletesItOnce()
    {
        // Arrange
        _existing.Add(Draft());
        var controller = CreateController(InventoryPermissions.ManageInventory);

        // Act
        var result = await controller.Delete("po-1");

        // Assert
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(PurchaseOrdersAdminController.Index), redirect.ActionName);
        _orders.Verify(store => store.DeleteAsync(It.Is<PurchaseOrder>(order => order.ItemId == "po-1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    private static PurchaseOrder Draft()
        => new()
        {
            ItemId = "po-1",
            Number = "PO-261120-AAAAA",
            Supplier = "Acme Supply",
            LocationId = "main",
            Status = PurchaseOrderStatus.Draft,
            Lines = [new PurchaseOrderLine { LineId = "line-1", StockItemId = "stock-1", Title = "Filter", Ordered = 5, UnitCost = 2m }],
        };

    /// <summary>
    /// A new purchase order costs in the site's default currency, not the first one in the list: the currency of new
    /// documents when Invoicing sets one, else the store's currency, else the first managed currency.
    /// </summary>
    [Theory]
    [InlineData(null, "usd", "USD")]
    [InlineData("EUR", "USD", "EUR")]
    [InlineData("JPY", "USD", "USD")]
    [InlineData(null, null, "CAD")]
    public async Task Create_StartsInTheSitesDefaultCurrency(string documentCurrency, string storeCurrency, string expected)
    {
        // Arrange
        _currencies =
        [
            new CurrencyDefinition { CurrencyCode = "CAD", DisplayName = "Canadian dollar" },
            new CurrencyDefinition { CurrencyCode = "EUR", DisplayName = "Euro" },
            new CurrencyDefinition { CurrencyCode = "USD", DisplayName = "US dollar" },
        ];
        _documentCurrency = documentCurrency;
        _storeCurrency = storeCurrency;
        var controller = CreateController(InventoryPermissions.ManageInventory);

        // Act
        var result = await controller.Create();

        // Assert
        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal(expected, Assert.IsType<PurchaseOrderEditViewModel>(view.Model).Currency);
    }

    private PurchaseOrdersAdminController CreateController(params Permission[] grants)
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        var locations = new Mock<IInventoryLocationService>();
        locations.Setup(service => service.GetLocationsAsync()).ReturnsAsync([new InventoryLocation { LocationId = "main", Name = "Main warehouse" }]);

        var currencies = new Mock<IProductCurrencyProvider>();
        currencies.Setup(provider => provider.GetCurrenciesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_currencies);

        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<CheckoutSettings>()).Returns(new CheckoutSettings { Currency = _storeCurrency });
        site.Setup(value => value.GetOrCreate<InvoicingSettings>()).Returns(new InvoicingSettings { DefaultCurrency = _documentCurrency });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var editor = new PurchaseOrderEditor(
            _orders.Object,
            Mock.Of<IStockItemStore>(),
            locations.Object,
            currencies.Object,
            siteService.Object,
            new InMemoryNumberSequence(),
            clock.Object,
            new PassThroughStringLocalizer<PurchaseOrderEditor>());

        // The services the form and delete actions do not use are passed as null.
        return new PurchaseOrdersAdminController(
            _orders.Object,
            editor,
            receiver: null,
            new PurchaseOrderOrdering(_orders.Object, [], clock.Object),
            TestSecurity.Granting(grants),
            lists: null,
            new ModelEditor<PurchaseOrderEditViewModel>(Mock.Of<IDisplayManager<PurchaseOrderEditViewModel>>(), Mock.Of<IUpdateModelAccessor>()),
            _notifier,
            Mock.Of<YesSqlSession>(),
            new PassThroughStringLocalizer<PurchaseOrdersAdminController>(),
            new EchoHtmlLocalizer<PurchaseOrdersAdminController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("buyer") } },
            Url = Mock.Of<IUrlHelper>(),
        };
    }
}
