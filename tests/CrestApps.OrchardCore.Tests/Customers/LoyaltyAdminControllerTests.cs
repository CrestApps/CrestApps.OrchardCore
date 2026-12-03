using CrestApps.OrchardCore.Customers;
using CrestApps.OrchardCore.Customers.Controllers;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Agent.Indexing;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Customers;

/// <summary>
/// The Rewards card of a customer's page changes points only when its form is valid: a guest, no points (or a number that
/// did not bind) or no reason shows the error on the customer's page and changes no points; and only someone who manages
/// customers changes them. These tests pin the order the card checks and saves in, as it was before its checks moved to
/// <see cref="CustomerBalanceRules"/>.
/// </summary>
public sealed class LoyaltyAdminControllerTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);

    private readonly Mock<ILoyaltyStore> _accounts = new();
    private readonly Mock<YesSqlSession> _session = new();
    private readonly InMemoryCustomerStore _customers = new();
    private readonly RecordingNotifier _notifier = new();

    public LoyaltyAdminControllerTests()
    {
        _customers.Customers.Add(new Customer { ItemId = "member", UserId = "user-1" });
        _customers.Customers.Add(new Customer { ItemId = "guest" });
    }

    /// <summary>
    /// Each invalid change shows an error on the customer's page and changes no points.
    /// </summary>
    [Theory]
    [InlineData("guest", 100, "Goodwill")]
    [InlineData("member", null, "Goodwill")]
    [InlineData("member", 0, "Goodwill")]
    [InlineData("member", 100, "  ")]
    public async Task Change_WhenTheFormIsInvalid_ShowsAnError_AndChangesNoPoints(string customerId, int? points, string reason)
    {
        // Arrange
        var controller = CreateController(CustomerPermissions.ManageCustomers);

        // Act
        var result = await controller.Change(customerId, points, reason);

        // Assert
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Edit", redirect.ActionName);
        Assert.Equal("CustomersAdmin", redirect.ControllerName);
        Assert.Equal(NotifyType.Error, Assert.Single(_notifier.Entries).Type);
        AssertNoPointsChanged();
    }

    /// <summary>
    /// A valid first change opens the customer's account once, with the points.
    /// </summary>
    [Fact]
    public async Task Change_WhenTheFormIsValid_GivesThePointsOnce()
    {
        // Arrange
        var controller = CreateController(CustomerPermissions.ManageCustomers);

        // Act
        var result = await controller.Change("member", 100, "Goodwill");

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(NotifyType.Success, Assert.Single(_notifier.Entries).Type);
        _accounts.Verify(store => store.CreateAsync(It.Is<LoyaltyAccount>(account => account.Points == 100), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Someone who can only view customers can't change their points.
    /// </summary>
    [Fact]
    public async Task Change_WithoutManageCustomers_IsForbidden_AndChangesNoPoints()
    {
        // Arrange
        var controller = CreateController(CustomerPermissions.ViewCustomers);

        // Act
        var result = await controller.Change("member", 100, "Goodwill");

        // Assert
        Assert.IsType<ForbidResult>(result);
        AssertNoPointsChanged();
    }

    private void AssertNoPointsChanged()
    {
        _accounts.Verify(store => store.CreateAsync(It.IsAny<LoyaltyAccount>(), It.IsAny<CancellationToken>()), Times.Never);
        _accounts.Verify(store => store.UpdateAsync(It.IsAny<LoyaltyAccount>(), It.IsAny<CancellationToken>()), Times.Never);
        _session.Verify(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private LoyaltyAdminController CreateController(params Permission[] grants)
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        var loyalty = new LoyaltyService(_accounts.Object, _session.Object, new FakeDistributedLock(), Mock.Of<ISiteService>(), clock.Object, new PassThroughStringLocalizer<LoyaltyService>());

        return new LoyaltyAdminController(
            _customers,
            _accounts.Object,
            loyalty,
            TestSecurity.Granting(grants),
            _notifier,
            new EchoHtmlLocalizer<LoyaltyAdminController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("manager") } },
        };
    }
}
