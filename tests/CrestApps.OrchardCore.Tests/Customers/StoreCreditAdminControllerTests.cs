using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Customers;
using CrestApps.OrchardCore.Customers.Controllers;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Tests.Agent.Indexing;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Customers;

/// <summary>
/// The Store credit card of a customer's page moves money only when its form is valid: a guest, no amount (or one that
/// did not bind), a currency that isn't three letters or no reason shows the error on the customer's page and changes
/// no credit; and only someone who manages customers changes it. These tests pin the order the card checks and saves in,
/// as it was before its checks moved to <see cref="CustomerBalanceRules"/>.
/// </summary>
public sealed class StoreCreditAdminControllerTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);

    private readonly Mock<IStoreCreditStore> _accounts = new();
    private readonly Mock<YesSqlSession> _session = new();
    private readonly InMemoryCustomerStore _customers = new();
    private readonly RecordingNotifier _notifier = new();

    public StoreCreditAdminControllerTests()
    {
        _customers.Customers.Add(new Customer { ItemId = "member", UserId = "user-1" });
        _customers.Customers.Add(new Customer { ItemId = "guest" });
    }

    /// <summary>
    /// Each invalid change shows an error on the customer's page and changes no credit.
    /// </summary>
    [Theory]
    [InlineData("guest", 25.0, "USD", "Goodwill")]
    [InlineData("member", null, "USD", "Goodwill")]
    [InlineData("member", 0.0, "USD", "Goodwill")]
    [InlineData("member", 25.0, "US", "Goodwill")]
    [InlineData("member", 25.0, "USD", "  ")]
    public async Task Change_WhenTheFormIsInvalid_ShowsAnError_AndChangesNoCredit(string customerId, double? amount, string currency, string reason)
    {
        // Arrange
        var controller = CreateController(CustomerPermissions.ManageCustomers);

        // Act
        var result = await controller.Change(customerId, (decimal?)amount, currency, reason);

        // Assert
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Edit", redirect.ActionName);
        Assert.Equal("CustomersAdmin", redirect.ControllerName);
        Assert.Equal(NotifyType.Error, Assert.Single(_notifier.Entries).Type);
        AssertNoCreditChanged();
    }

    /// <summary>
    /// A valid first credit opens the customer's account once, with the amount.
    /// </summary>
    [Fact]
    public async Task Change_WhenTheFormIsValid_GivesTheCreditOnce()
    {
        // Arrange
        var controller = CreateController(CustomerPermissions.ManageCustomers);

        // Act
        var result = await controller.Change("member", 25m, " usd ", "Goodwill");

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(NotifyType.Success, Assert.Single(_notifier.Entries).Type);
        _accounts.Verify(store => store.CreateAsync(It.Is<StoreCreditAccount>(account => account.Balance == 25m && account.Currency == "USD"), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Someone who can only view customers can't change their store credit.
    /// </summary>
    [Fact]
    public async Task Change_WithoutManageCustomers_IsForbidden_AndChangesNoCredit()
    {
        // Arrange
        var controller = CreateController(CustomerPermissions.ViewCustomers);

        // Act
        var result = await controller.Change("member", 25m, "USD", "Goodwill");

        // Assert
        Assert.IsType<ForbidResult>(result);
        AssertNoCreditChanged();
    }

    private void AssertNoCreditChanged()
    {
        _accounts.Verify(store => store.CreateAsync(It.IsAny<StoreCreditAccount>(), It.IsAny<CancellationToken>()), Times.Never);
        _accounts.Verify(store => store.UpdateAsync(It.IsAny<StoreCreditAccount>(), It.IsAny<CancellationToken>()), Times.Never);
        _session.Verify(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private StoreCreditAdminController CreateController(params Permission[] grants)
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        var storeCredit = new StoreCreditService(_accounts.Object, _session.Object, new FakeDistributedLock(), clock.Object, Mock.Of<IBalanceLedgerArchive>());

        return new StoreCreditAdminController(
            _customers,
            _accounts.Object,
            storeCredit,
            TestSecurity.Granting(grants),
            _notifier,
            new EchoHtmlLocalizer<StoreCreditAdminController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("manager") } },
        };
    }
}
