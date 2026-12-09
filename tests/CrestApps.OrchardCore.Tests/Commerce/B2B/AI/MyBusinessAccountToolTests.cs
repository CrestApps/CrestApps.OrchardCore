using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Accounts.B2B.AI;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Commerce.B2B.AI;

/// <summary>
/// The business buyer self-service tools of the follow-up to PR 1334 (issue #1412, M7) act only on the account the
/// signed-in buyer buys for, as the Business account page does: a buyer sees their own orders and an admin every buyer's
/// and the orders waiting for approval; only an admin decides, and only on the account's own orders. The account's tax
/// id, billing e-mail and punchout key never leave the tool.
/// </summary>
public sealed class MyBusinessAccountToolTests
{
    private readonly ContentItem _account;
    private readonly List<Order> _orders = [];
    private readonly List<(Order Order, OrderCancelReason Reason)> _canceled = [];

    public MyBusinessAccountToolTests()
    {
        _account = new ContentItem { ContentItemId = "northwind", ContentItemVersionId = "v1", ContentType = "Account", DisplayText = "Northwind", Published = true, Latest = true };
        _account.Alter<AccountMembersPart>(part => part.Members =
        [
            new AccountMember { UserId = AgentToolTestContext.UserId, UserName = "admin", Email = "admin@northwind.example", Role = AccountMemberRole.Admin },
            new AccountMember { UserId = "u-tom", UserName = "tom", Email = "tom@northwind.example", Role = AccountMemberRole.Member },
        ]);
        _account.Alter<B2BAccountPart>(part =>
        {
            part.Enabled = true;
            part.TaxId = "TAX-SECRET-42";
            part.BillingEmail = "billing-secret@northwind.example";
            part.Terms = new AccountTerms { NetDays = 30, CreditLimit = 1000m };
            part.MonthlyBudget = 5000m;
            part.OrderLimits = [new BuyerOrderLimit { UserId = "u-tom", Limit = 250m }];
            part.Punchout = new AccountPunchout { Enabled = true, UserId = "u-tom", KeyHash = "PUNCHOUT-HASH" };
        });

        _orders.Add(new Order { ItemId = "o-1", OrderNumber = "1001", AccountId = "northwind", UserId = "u-tom", CustomerEmail = "tom@northwind.example", Status = OrderStatus.AwaitingPayment, Currency = "USD", Total = 400m, CreatedUtc = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc), Approval = new OrderApproval { Status = OrderApprovalStatus.Pending, Amount = 400m, Currency = "USD", Reason = "it's over your order limit", RequestedBy = "tom", RequestedUtc = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc) } });
        _orders.Add(new Order { ItemId = "o-2", OrderNumber = "1002", AccountId = "northwind", UserId = AgentToolTestContext.UserId, CustomerEmail = "admin@northwind.example", Status = OrderStatus.Paid, Currency = "USD", Total = 90m, CreatedUtc = new DateTime(2026, 11, 21, 0, 0, 0, DateTimeKind.Utc) });
        _orders.Add(new Order { ItemId = "o-9", OrderNumber = "9009", AccountId = "contoso", UserId = "u-zoe", Status = OrderStatus.AwaitingPayment, Currency = "USD", Total = 900m, Approval = new OrderApproval { Status = OrderApprovalStatus.Pending, Amount = 900m, Currency = "USD" } });
    }

    [Fact]
    public async Task GetMyBusinessAccount_ShowsAnAdminTheTermsOrdersAndApprovals_WithoutTheAccountsSecrets()
    {
        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetMyBusinessAccountTool(), Build(), new());

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("Northwind", json.GetProperty("account").GetString());
        Assert.Equal("Admin", json.GetProperty("yourRole").GetString());
        Assert.Equal(30, json.GetProperty("terms").GetProperty("netDays").GetInt32());
        Assert.Equal(2, json.GetProperty("recentOrders").GetArrayLength());
        Assert.Equal("o-1", Assert.Single(json.GetProperty("waitingForYourApproval").EnumerateArray()).GetProperty("orderId").GetString());
        Assert.DoesNotContain("TAX-SECRET-42", result, StringComparison.Ordinal);
        Assert.DoesNotContain("billing-secret", result, StringComparison.Ordinal);
        Assert.DoesNotContain("PUNCHOUT-HASH", result, StringComparison.Ordinal);
        Assert.DoesNotContain("9009", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMyBusinessAccount_ShowsABuyerTheirOwnOrdersAndLimit_AndNoApprovals()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new GetMyBusinessAccountTool(), Build(userId: "u-tom"), new()));

        // Assert
        Assert.Equal("Member", json.GetProperty("yourRole").GetString());
        Assert.Equal(250m, json.GetProperty("yourOrderLimit").GetDecimal());
        Assert.Equal("1001", Assert.Single(json.GetProperty("recentOrders").EnumerateArray()).GetProperty("number").GetString());
        Assert.False(json.TryGetProperty("waitingForYourApproval", out _));
    }

    [Fact]
    public async Task GetMyBusinessAccount_AnswersSomeoneWhoBuysForNoAccount_AndRefusesSomeoneNotSignedIn()
    {
        // Act
        var none = await AgentToolTestContext.InvokeAsync(new GetMyBusinessAccountTool(), Build(userId: "u-nobody"), new());
        var anonymous = await AgentToolTestContext.InvokeAsync(new GetMyBusinessAccountTool(), Build(signedIn: false), new());
        var someoneElses = await AgentToolTestContext.InvokeAsync(new GetMyBusinessAccountTool(), Build(), new() { ["contentItemId"] = "contoso" });

        // Assert
        Assert.Equal(MyBusinessAccountToolResults.NotABuyer, none);
        Assert.Equal(B2BAccountsAIToolBase.NotAllowedMessage, anonymous);
        Assert.StartsWith("Nothing was done: 'contentItemId' is not an argument", someoneElses, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DecideMyBusinessOrderApproval_LetsAnAdminRejectTheAccountsWaitingOrder()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new DecideMyBusinessOrderApprovalTool(), Build(), new() { ["orderId"] = "o-1", ["decision"] = "reject", ["note"] = "Too much this month." }));

        // Assert
        var order = _orders[0];

        Assert.Equal("rejected", json.GetProperty("decision").GetString());
        Assert.Equal(OrderApprovalStatus.Rejected, order.Approval.Status);
        Assert.Equal("Too much this month.", order.Approval.Note);
        Assert.Equal("admin", order.Approval.DecidedBy);
        Assert.Equal(OrderCancelReason.Rejected, Assert.Single(_canceled).Reason);
    }

    [Fact]
    public async Task DecideMyBusinessOrderApproval_RefusesAMember_AnotherAccountsOrder_AndAnOrderNotWaiting()
    {
        // Act
        var member = await AgentToolTestContext.InvokeAsync(new DecideMyBusinessOrderApprovalTool(), Build(userId: "u-tom"), new() { ["orderId"] = "o-1", ["decision"] = "approve" });
        var others = await AgentToolTestContext.InvokeAsync(new DecideMyBusinessOrderApprovalTool(), Build(), new() { ["orderId"] = "o-9", ["decision"] = "approve" });
        var paid = await AgentToolTestContext.InvokeAsync(new DecideMyBusinessOrderApprovalTool(), Build(), new() { ["orderId"] = "o-2", ["decision"] = "approve" });
        var wrong = await AgentToolTestContext.InvokeAsync(new DecideMyBusinessOrderApprovalTool(), Build(), new() { ["orderId"] = "o-1", ["decision"] = "maybe" });

        // Assert
        Assert.Equal(MyBusinessAccountToolResults.NotAnAdmin, member);
        Assert.StartsWith("Nothing was decided: your account has no order with the id 'o-9'.", others, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was decided: order 1002 is not waiting for approval.", paid, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was decided: decision must be approve or reject.", wrong, StringComparison.Ordinal);
        Assert.Equal(OrderApprovalStatus.Pending, _orders[0].Approval.Status);
        Assert.Equal(OrderApprovalStatus.Pending, _orders[2].Approval.Status);
        Assert.Empty(_canceled);
    }

    private ServiceProvider Build(bool signedIn = true, string userId = null, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        if (userId is not null)
        {
            var accessor = new HttpContextAccessor
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                    [
                        new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId),
                        new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, userId),
                    ], "Test")),
                },
            };

            services.AddSingleton<IHttpContextAccessor>(accessor);
        }

        var accounts = new Mock<IB2BAccountStore>();
        accounts.Setup(store => store.FindByBuyerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => _account.Get<AccountMembersPart>(nameof(AccountMembersPart)).FindMember(id) is null ? null : new B2BAccount(_account));
        services.AddSingleton(accounts.Object);
        services.AddScoped<B2BAccountService>();

        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_orders.FirstOrDefault(order => order.ItemId == id)));
        orders.Setup(store => store.PageAsync(It.IsAny<OrderQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrderQuery query, int skip, int take, CancellationToken _) =>
            {
                IReadOnlyList<Order> matches = [.. _orders
                    .Where(order => query.AccountId is null || order.AccountId == query.AccountId)
                    .Where(order => query.UserId is null || order.UserId == query.UserId)
                    .Where(order => query.Statuses is not { Count: > 0 } || query.Statuses.Contains(order.Status))
                    .Where(order => query.CreatedOnOrAfter is null || order.CreatedUtc >= query.CreatedOnOrAfter)
                    .OrderByDescending(order => order.CreatedUtc)];

                return (matches.Count, matches.Skip(skip).Take(take).ToList());
            });
        orders.Setup(store => store.UpdateAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);
        services.AddSingleton(orders.Object);

        var orderService = new Mock<IOrderService>();
        orderService.Setup(service => service.AddNoteAsync(It.IsAny<Order>(), It.IsAny<string>(), It.IsAny<OrderNoteKind>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<string>());
        orderService.Setup(service => service.CancelAsync(It.IsAny<Order>(), It.IsAny<OrderCancelReason>(), It.IsAny<CancellationToken>()))
            .Callback((Order order, OrderCancelReason reason, CancellationToken _) => _canceled.Add((order, reason)))
            .ReturnsAsync(true);

        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<CheckoutSettings>()).Returns(new CheckoutSettings { Currency = "USD" });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);
        services.AddSingleton(siteService.Object);

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc));

        services.AddScoped(provider => new B2BApprovalService(
            provider.GetRequiredService<IOrderStore>(),
            orderService.Object,
            siteService.Object,
            CommerceEmailSenders.Create(new ServiceCollection().BuildServiceProvider()),
            clock.Object,
            new PassThroughStringLocalizer<B2BApprovalService>(),
            Mock.Of<IShopperCurrency>(),
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<LinkGenerator>()));

        var transactions = new Mock<ITransactionStore>();
        transactions.Setup(store => store.GetByParentReferenceAsync(AccountsConstants.ReferenceTypes.Account, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Transaction>());
        services.AddSingleton(transactions.Object);
        services.AddScoped<AccountTermsService>();
        services.AddScoped<BusinessAccountPage>();

        return services.BuildServiceProvider();
    }
}
