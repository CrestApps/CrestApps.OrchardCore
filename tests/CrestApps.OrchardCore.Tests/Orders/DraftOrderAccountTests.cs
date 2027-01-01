using CrestApps.OrchardCore.Accounts.B2B.Handlers;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Orders.Api;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Tests.Commerce.B2B;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// Whose account an order is when staff change who it is for, and what its own buyer sees while another account pays it.
/// </summary>
public sealed class DraftOrderAccountTests
{
    [Theory]
    [InlineData("ana", "ana@fabrikam.example", "account-1")]
    [InlineData("a-colleague", "colleague@fabrikam.example", "account-1")]
    [InlineData("bob", "bob@example.com", null)]
    [InlineData("of-another-account", "buyer@contoso.example", "account-2")]

    // Emails nobody signs in with: the account's billing address, and someone else's.
    [InlineData(null, "AP@fabrikam.example", "account-1")]
    [InlineData(null, "jane@example.com", null)]

    // A member's email that they don't sign in with.
    [InlineData(null, "colleague@fabrikam.example", "account-1")]

    // The billing address again, whose clerk has a login but doesn't buy for the account.
    [InlineData("clerk", "AP@fabrikam.example", "account-1")]

    // The email it had, which Ana doesn't sign in with any more.
    [InlineData(null, "ana@old.example", "account-1")]
    [InlineData("bob", "ana@old.example", "account-1")]

    // And when Ana's user is gone.
    [InlineData("bob", "ana@old.example", null, true)]
    public async Task ADraftForSomeoneElse_IsTheirAccounts(string customerId, string email, string expected, bool isGone = false)
    {
        // Arrange
        var order = new Order
        {
            ItemId = "order-1",
            OrderNumber = "D-1",
            Status = OrderStatus.Draft,
            Channel = OrderChannels.Draft,
            Currency = "USD",
            UserId = "ana",
            CustomerEmail = "ana@old.example",
            AccountId = "account-1",
            PurchaseOrderNumber = "PO-7",
            Invoice = new OrderInvoice { IsForApproval = true },
            Approval = new OrderApproval { Status = OrderApprovalStatus.Pending },
            Lines = [new OrderLine { LineId = "saved", ContentItemId = "blanket", Quantity = 1 }],
        };
        var carts = new Mock<ICartService>();
        carts.Setup(service => service.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>())).ReturnsAsync((Cart cart, CancellationToken _) => new CartPricing
        {
            Cart = cart,
            Currency = "USD",
            Lines = [new CartLinePricing { Line = new CartLine { LineId = "saved", ContentItemId = "blanket", Quantity = 1 }, Price = new PriceResult(20m, "USD", 1), UnitPrice = 20m }],
        });

        var clock = new StubClock(new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc));
        var orders = new OrderService(Mock.Of<IOrderStore>(), [], new InMemoryNumberSequence(), new InMemoryTimelineService(), clock, NullLogger<OrderService>.Instance);
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        var signedUp = customerId is null ? null : Mock.Of<IUser>();
        users.Setup(manager => manager.FindByEmailAsync(email)).ReturnsAsync(signedUp);
        users.Setup(manager => manager.GetUserIdAsync(signedUp)).ReturnsAsync(customerId);
        users.Setup(manager => manager.FindByIdAsync("ana")).ReturnsAsync(isGone ? null : Mock.Of<IUser>());
        var accounts = new Mock<IB2BAccountStore>();
        var first = TestB2BAccounts.Create(id: "account-1", configure: part => part.BillingEmail = "ap@fabrikam.example", members: [new AccountMember { UserId = "ana", Role = AccountMemberRole.Member }, new AccountMember { UserId = "a-colleague", Email = "colleague@fabrikam.example", Role = AccountMemberRole.Member }]);
        var second = TestB2BAccounts.Create(id: "account-2", members: [new AccountMember { UserId = "of-another-account", Role = AccountMemberRole.Member }]);
        accounts.Setup(store => store.FindByBuyerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => new[] { first, second }.FirstOrDefault(account => account.FindBuyer(userId) is not null));

        accounts.Setup(store => store.FindByIdAsync("account-1", It.IsAny<CancellationToken>())).ReturnsAsync(first);

        var services = new ServiceCollection()
            .AddSingleton<IOrderEventHandler>(new B2BOrderHandler(new B2BAccountService(accounts.Object, new HttpContextAccessor())))
            .BuildServiceProvider();
        var service = new DraftOrderService(carts.Object, orders, Mock.Of<IOrderStore>(), null, users.Object, services, null, clock, new PassThroughStringLocalizer<DraftOrderService>(), null);

        // Act
        var (saved, problems) = await service.SaveAsync(
            order,
            new DraftOrderInput { CustomerEmail = email, ShownCurrency = "USD", Lines = [new DraftOrderLineInput("saved", "blanket", VariantId: null, Quantity: 1)] },
            "staff",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(problems);
        Assert.Equal(saved.UserId is not null, saved.Invoice.IsForApproval);
        Assert.Equal(saved.UserId is null ? "staff" : null, saved.Invoice.CreatedBy);
        carts.Verify(service => service.PriceAsync(It.Is<Cart>(cart => cart.UserId == saved.UserId), It.IsAny<CancellationToken>()), Times.AtLeastOnce);
        Assert.Equal(email == "ana@old.example" && !isGone ? "ana" : customerId, saved.UserId);
        Assert.Equal(expected, saved.AccountId);
        Assert.Equal(expected == "account-1" && email != "colleague@fabrikam.example", saved.Approval is not null);
        Assert.Equal(email == "AP@fabrikam.example", saved.Approval?.HidesReasonFromBuyer == true);
        Assert.Equal(expected == "account-1" ? "PO-7" : null, saved.PurchaseOrderNumber);
    }

    [Theory]
    [InlineData("bob", false)]
    [InlineData(null, false)]
    [InlineData("of-another-account", true)]
    public async Task AnOrderAnAccountMeansToPay_KeepsItsApproval_WhoeverStaffGiveItTo(string userId, bool isTheirAccounts)
    {
        // Arrange
        var accounts = new Mock<IB2BAccountStore>();
        accounts.Setup(store => store.FindByBuyerAsync("of-another-account", It.IsAny<CancellationToken>())).ReturnsAsync(TestB2BAccounts.Create(id: "account-2"));

        var order = new Order
        {
            UserId = userId,
            CustomerEmail = "jane@example.com",
            AccountId = "account-1",
            PayersAccount = new OrderPayersAccount(),
            Approval = new OrderApproval { Status = OrderApprovalStatus.Pending },
        };

        // Act
        await new B2BOrderHandler(new B2BAccountService(accounts.Object, new HttpContextAccessor())).UserChangedAsync(new OrderUserChangedContext(order, previousUserId: null), TestContext.Current.CancellationToken);

        // Assert: a buyer of another account has that account's limits.
        Assert.Equal((isTheirAccounts ? "account-2" : "account-1", !isTheirAccounts, !isTheirAccounts), (order.AccountId, order.PayersAccount is not null, order.Approval is not null));
    }

    [Theory]
    [InlineData("staff", false, false, false)]
    [InlineData("staff", true, false, true)]
    [InlineData(null, false, true, true)]
    public void ADraft_IsOpenToItsBuyer_OnceSentOrKeptForAnApproval(string createdBy, bool isSent, bool isForApproval, bool expected)
    {
        // Arrange: another account was asked to approve that it pays the order.
        var order = new Order
        {
            Status = OrderStatus.Draft,
            AccountId = "account-1",
            PayersAccount = new OrderPayersAccount(),
            Approval = new OrderApproval { Status = OrderApprovalStatus.Pending },
            Invoice = new OrderInvoice { CreatedBy = createdBy, SentUtc = isSent ? DateTime.UtcNow : null, IsForApproval = isForApproval },
        };

        // Act
        var isOpen = order.IsOpenToBuyer();

        // Assert
        Assert.Equal(expected, isOpen);
    }

    [Theory]
    [InlineData(false, null, "OWN-1")]
    [InlineData(true, "account-1", "PO-123")]
    public void AnOrderAnotherAccountPays_ShowsItsOwnBuyerNothingOfThatAccount(bool forStaff, string accountId, string number)
    {
        // Arrange
        var order = new Order
        {
            Currency = "USD",
            AccountId = "account-1",
            PurchaseOrderNumber = "PO-123",
            PayersAccount = new OrderPayersAccount { PurchaseOrderNumber = "OWN-1" },
            Approval = new OrderApproval { Status = OrderApprovalStatus.Pending },
        };

        // Act
        var shown = OrderApiMapper.ToApi(order, isOwed: true, payUrl: null, forStaff);
        order.PaidUtc = DateTime.UtcNow;
        var paid = OrderApiMapper.ToApi(order, isOwed: false, payUrl: null, forStaff);

        // Assert: once that account paid it, it is theirs.
        Assert.Equal((accountId, number, forStaff), (shown.AccountId, shown.PurchaseOrderNumber, shown.Approval is not null));
        Assert.Equal(("account-1", "PO-123"), (paid.AccountId, paid.PurchaseOrderNumber));
    }
}
