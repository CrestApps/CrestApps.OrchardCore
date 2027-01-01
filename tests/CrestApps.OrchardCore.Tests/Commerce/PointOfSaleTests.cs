using System.Security.Claims;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PointOfSale;
using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Tests.Commerce;

/// <summary>
/// Cash at the till: what was handed over pays up to what's due, the rest is the change, and the drawer is expected to
/// hold the float, the cash kept and what was put in less what was taken out.
/// </summary>
public sealed class PointOfSaleTests
{
    [Fact]
    public void ManagingRegisters_LetsStaffSell_ButSellingDoesntLetThemManage()
    {
        Assert.Contains(PosPermissions.ManageRegisters, PosPermissions.SellAtRegister.ImpliedBy);
        Assert.DoesNotContain(PosPermissions.SellAtRegister, PosPermissions.ManageRegisters.ImpliedBy ?? []);
    }

    [Theory]
    [InlineData(20, "USD", "2000")]
    [InlineData(12.5, "USD", "1250")]
    [InlineData(1000, "JPY", "1000")]
    public void CashHandedOver_IsItsOwnReference_InMinorUnits(decimal amount, string currency, string reference)
    {
        Assert.Equal(reference, PosCashTenderProvider.ToReference(amount, currency));
        Assert.Equal(amount, PosCashTenderProvider.FromReference(reference, currency));
    }

    [Theory]
    [InlineData("")]
    [InlineData("-100")]
    [InlineData("0")]
    [InlineData("abc")]
    public void AReferenceThatIsntCash_IsNothing(string reference)
        => Assert.Null(PosCashTenderProvider.FromReference(reference, "USD"));

    [Fact]
    public async Task Cash_IsTakenOnlyAtARegister()
    {
        var provider = new PosCashTenderProvider(Mock.Of<IStringLocalizer<PosCashTenderProvider>>(localizer => localizer[It.IsAny<string>()] == new LocalizedString("Cash", "Cash")));
        var invoice = new CheckoutInvoice { Currency = "USD" };
        var online = new CheckoutSession { SessionId = "online" };
        var counter = new CheckoutSession { SessionId = "counter" };
        counter.Put(new CheckoutCounterSale { RegisterId = "register-1" });

        var none = await provider.GetTendersAsync(new CheckoutTenderContext(invoice, new CheckoutFlow(online), ["2000"]), TestContext.Current.CancellationToken);
        var some = await provider.GetTendersAsync(new CheckoutTenderContext(invoice, new CheckoutFlow(counter), ["2000"]), TestContext.Current.CancellationToken);

        Assert.Empty(none);
        Assert.Equal(20m, some.Single().Amount);
    }

    [Fact]
    public void TheChange_IsWhatWasHandedOverLessWhatItPaid()
    {
        var session = new CheckoutSession();
        var selection = new CheckoutTenderSelection();
        selection.Add(PosConstants.CashTenderKey, "500");
        selection.Add(PosConstants.CashTenderKey, "2000");
        session.Put(selection);

        var invoice = new CheckoutInvoice
        {
            Currency = "USD",
            Tenders =
            [
                new TenderLine { ProviderKey = PosConstants.CashTenderKey, Reference = "500", Amount = 5m },
                new TenderLine { ProviderKey = PosConstants.CashTenderKey, Reference = "2000", Amount = 11m },
            ],
        };

        Assert.Equal(9m, PosSaleService.GetChange(session, invoice));
    }

    [Fact]
    public void TheDrawer_ShouldHoldTheFloat_TheCashKept_AndWhatWasPutInLessTakenOut()
    {
        var shift = new RegisterShift
        {
            OpeningFloat = 100m,
            CashMovements =
            [
                new RegisterCashMovement { Amount = 20m, Reason = "Change from the bank" },
                new RegisterCashMovement { Amount = -16m, Reason = "Refund of order 1" },
            ],
        };

        Assert.Equal(170m, shift.GetExpectedCash(cashKeptForSales: 66m));
    }

    /// <summary>
    /// The till shows its drawer's currency and the shift adds it up, so a sale is priced in it: a register without a currency
    /// of its own used to sell a product priced in another currency at the same number, and stored the sale without one. A till
    /// that names a market sells in the market's.
    /// </summary>
    [Theory]
    [InlineData(null, false, null, "USD")]
    [InlineData(null, true, null, "USD")]
    [InlineData("CAD", false, null, "CAD")]
    [InlineData("CAD", true, null, "CAD")]
    [InlineData(null, false, "EUR", "EUR")]
    public async Task ASale_IsPricedInItsDrawersCurrency_OrTheMarketsATillNames(string registerCurrency, bool withDepartment, string market, string expected)
    {
        // Arrange: the cart service prices in the market's currency, or else in the cart's.
        string asked = null;
        var carts = new Mock<ICartService>();
        carts
            .Setup(service => service.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>()))
            .Callback((Cart cart, CancellationToken _) => asked = cart.Currency)
            .ReturnsAsync((Cart cart, CancellationToken _) => new CartPricing
            {
                Cart = cart,
                Currency = market ?? cart.Currency,
                Lines = [new CartLinePricing { Line = cart.Lines[0], Title = "Mug", UnitPrice = 20m, LineTotal = 20m }],
            });

        var departments = new Mock<IPosDepartmentStore>();
        departments
            .Setup(store => store.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PosDepartment { ItemId = "bakery", Name = "Bakery" }]);

        // The order isn't made, so the sale ends there.
        CartPricing sold = null;
        var orders = new Mock<IOrderService>();
        orders
            .Setup(service => service.CreateFromCartAsync(It.IsAny<CartPricing>(), It.IsAny<Action<Order>>(), It.IsAny<CancellationToken>()))
            .Callback((CartPricing pricing, Action<Order> _, CancellationToken _) => sold = pricing)
            .ReturnsAsync(new OrderCreationResult(new Order(), ["Stop here."]));
        var service = new PosSaleService(carts.Object, departments.Object, orders.Object, null, null, null, null, null, new StubClock(new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc)), new PassThroughStringLocalizer<PosSaleService>());
        var register = new Register { ItemId = "register-1", Currency = registerCurrency };
        var shift = new RegisterShift { ItemId = "shift-1", Currency = registerCurrency ?? "USD" };
        var lines = new List<PosSaleLine> { new() { ProductId = "mug", Quantity = 1 } };

        if (withDepartment)
        {
            lines.Add(new PosSaleLine { DepartmentId = "bakery", Amount = 4m, Quantity = 1 });
        }

        // Act
        var result = await service.StartAsync(register, shift, lines, buyer: null, new ClaimsPrincipal(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Stop here."], result.Problems);
        Assert.Equal(registerCurrency ?? "USD", asked);
        Assert.Equal(expected, sold.Currency);
    }
}
