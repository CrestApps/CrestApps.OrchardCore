using System.Security.Claims;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Commerce.B2B;

/// <summary>
/// A account buyer pays a deposit at checkout and puts the rest on the account's account, up to its credit limit, and
/// gives a purchase order number when the account asks for one.
/// </summary>
public sealed class B2BAccountsTests
{
    private const string BuyerId = "buyer-1";

    [Fact]
    public void AnAccountPaymentsReference_NamesTheAccountAndTheCheckout()
    {
        var reference = AccountTermsService.ToReference("account-1", "session-1");

        Assert.Equal(("account-1", "session-1"), AccountTermsService.FromReference(reference));
        Assert.Equal((null, null), AccountTermsService.FromReference("nonsense"));
    }

    [Theory]
    [InlineData(20, null, 48)]
    [InlineData(0, null, 60)]
    [InlineData(100, null, 0)]
    [InlineData(20, 30.0, 30)]
    public async Task WhatGoesOnAccount_IsTheOrderLessItsDeposit_UpToTheCreditLeft(decimal depositPercent, double? creditLimit, decimal onAccount)
    {
        var account = Account(new AccountTerms { NetDays = 30, DepositPercent = depositPercent, CreditLimit = (decimal?)creditLimit });
        var terms = CreateTerms(account);

        var (found, amount) = await terms.GetForCheckoutAsync(Flow(), new CheckoutInvoice { Currency = "USD", GrandTotal = 60m }, TestContext.Current.CancellationToken);

        Assert.Same(account, found);
        Assert.Equal(onAccount, amount);
    }

    [Fact]
    public async Task AnAccountWithoutTerms_OrAnOrderInAnotherCurrency_PaysAtCheckout()
    {
        var withoutTerms = CreateTerms(Account(new AccountTerms()));
        var withTerms = CreateTerms(Account(new AccountTerms { NetDays = 30 }));

        Assert.Null((await withoutTerms.GetForCheckoutAsync(Flow(), new CheckoutInvoice { Currency = "USD", GrandTotal = 60m }, TestContext.Current.CancellationToken)).Account);
        Assert.Null((await withTerms.GetForCheckoutAsync(Flow(), new CheckoutInvoice { Currency = "EUR", GrandTotal = 60m }, TestContext.Current.CancellationToken)).Account);
    }

    [Fact]
    public async Task ARegistersSale_IsntPaidOnAccount()
    {
        var terms = CreateTerms(Account(new AccountTerms { NetDays = 30 }));
        var flow = Flow();
        flow.Session.Put(new CheckoutCounterSale { RegisterId = "register-1" });

        Assert.Null((await terms.GetForCheckoutAsync(flow, new CheckoutInvoice { Currency = "USD", GrandTotal = 60m }, TestContext.Current.CancellationToken)).Account);
    }

    [Fact]
    public async Task AnAccountThatAsksForAPurchaseOrderNumber_DoesntCheckOutWithoutOne()
    {
        var account = Account(new AccountTerms { RequirePurchaseOrder = true });
        var order = new Order { ItemId = "order-1", UserId = "buyer-1" };
        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(order);
        var step = new B2BCheckoutStepService(B2BAccounts(account), orders.Object, Approvals(orders.Object), new PassThroughStringLocalizer<B2BCheckoutStepService>());
        var session = Flow().Session as CheckoutSession;

        var missing = await step.SaveAsync(session, " ", TestContext.Current.CancellationToken);
        var saved = await step.SaveAsync(session, " PO-77812 ", TestContext.Current.CancellationToken);

        Assert.Contains("purchaseOrderNumber", missing.Keys);
        Assert.Empty(saved);
        Assert.Equal("PO-77812", order.PurchaseOrderNumber);
        Assert.Equal("account-1", order.AccountId);
        Assert.Equal("PO-77812", B2BCheckoutStepService.GetPurchaseOrderNumber(session));
    }

    [Fact]
    public async Task AnOrderOverABuyersLimit_OrPastTheMonthlyBudget_NeedsApproval_ButNotAnAdmins()
    {
        var account = Account(new AccountTerms());
        var buyer = new AccountBuyer { UserId = "buyer-2", Role = AccountMemberRole.Member, OrderLimit = 50m };
        var admin = account.Buyers[0];
        var orders = PaidThisMonth(80m);
        var approvals = Approvals(orders.Object);

        Assert.Contains("order limit", await approvals.GetReasonAsync(account, buyer, 60m, "USD", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Null(await approvals.GetReasonAsync(account, buyer, 50m, "USD", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Null(await approvals.GetReasonAsync(account, admin, 600m, "USD", cancellationToken: TestContext.Current.CancellationToken));

        account.Part.MonthlyBudget = 100m;

        Assert.Equal(80m, (await approvals.GetSpentThisMonthAsync(account, "USD", cancellationToken: TestContext.Current.CancellationToken)).Amount);
        Assert.Contains("monthly budget", await approvals.GetReasonAsync(account, buyer, 30m, "USD", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Null(await approvals.GetReasonAsync(account, buyer, 20m, "USD", cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TheBusinessAccountStep_SendsAnOrderForApproval_AndPassesOnceItsApproved()
    {
        var account = TestB2BAccounts.Create(
            configure: part =>
            {
                part.Terms = new AccountTerms();
                part.OrderLimits = [new BuyerOrderLimit { UserId = "buyer-2", Limit = 50m }];
            },
            members:
            [
                new AccountMember { UserId = BuyerId, Role = AccountMemberRole.Admin },
                new AccountMember { UserId = "buyer-2", UserName = "sam", Role = AccountMemberRole.Member },
            ]);

        var order = new Order { ItemId = "order-1", OrderNumber = "261020-APPRV1", UserId = "buyer-2", Status = OrderStatus.AwaitingPayment };
        var orders = PaidThisMonth(0m);
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var approvals = Approvals(orders.Object);
        var step = new B2BCheckoutStepService(B2BAccounts(account, "buyer-2"), orders.Object, approvals, new PassThroughStringLocalizer<B2BCheckoutStepService>());
        var session = Flow("buyer-2").Session as CheckoutSession;
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 60m });

        Assert.Contains("approval", (await step.SaveAsync(session, null, requestApproval: false, TestContext.Current.CancellationToken)).Keys);
        Assert.Null(order.Approval);

        Assert.Contains("approval", (await step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken)).Keys);
        Assert.Equal(OrderApprovalStatus.Pending, order.Approval.Status);
        Assert.Equal(60m, order.Approval.Amount);
        Assert.NotNull(order.Invoice);
        Assert.False(CrestApps.OrchardCore.Orders.Services.QuoteService.CanPay(order, DateTime.UtcNow));
        Assert.Null(B2BCheckoutStepService.GetPurchaseOrderNumber(session));

        Assert.True(await approvals.DecideAsync(account, order, approve: true, "admin", "OK for this one", TestContext.Current.CancellationToken));
        Assert.True(CrestApps.OrchardCore.Orders.Services.QuoteService.CanPay(order, DateTime.UtcNow));
        Assert.Empty(await step.SaveAsync(session, "PO-1", requestApproval: false, TestContext.Current.CancellationToken));

        // An order that grows past what was approved needs approval again.
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 75m });

        Assert.Contains("approval", (await step.SaveAsync(session, "PO-1", requestApproval: false, TestContext.Current.CancellationToken)).Keys);
    }

    [Fact]
    public async Task AnAdminsDecision_EmailsTheBuyer_AsItsOwnKindOfEmail_WithTheOrder()
    {
        var order = new Order
        {
            ItemId = "order-1",
            OrderNumber = "261020-APPRV2",
            UserId = "buyer-1",
            CustomerEmail = "buyer@example.com",
            Status = OrderStatus.AwaitingPayment,
            Approval = new OrderApproval { Status = OrderApprovalStatus.Pending },
        };

        var emails = new RecordingCommerceEmailSender();
        var approvals = Approvals(PaidThisMonth(0m).Object, emails);

        Assert.True(await approvals.DecideAsync(account: null, order, approve: true, "admin", null, TestContext.Current.CancellationToken));

        var (email, content) = Assert.Single(emails.Sent);

        Assert.Equal(B2BApprovalService.ApprovalDecidedEmailKind, email.Kind);
        Assert.Equal("buyer@example.com", email.To);
        Assert.Same(order, email.Models[OrderEmailModels.OrderName]);
        Assert.Equal("Order 261020-APPRV2 was approved", content.Subject);
        Assert.Contains("admin approved order 261020-APPRV2. Pay it from your orders to place it.", content.Html);
        Assert.StartsWith("admin approved order 261020-APPRV2.", content.Text);
    }

    [Fact]
    public async Task ANoteOfSeveralLines_IsKeptWhole_UpToWhatThePageAllows()
    {
        // The page takes 1000 characters and counts a line break as one, but the browser posts it as two.
        var typed = string.Join('\n', Enumerable.Repeat(new string('a', 99), 10)) + "!";
        var order = new Order
        {
            ItemId = "order-1",
            OrderNumber = "261020-APPRV3",
            Status = OrderStatus.AwaitingPayment,
            Approval = new OrderApproval { Status = OrderApprovalStatus.Pending },
        };

        Assert.Equal(1000, typed.Length);
        Assert.True(await Approvals(PaidThisMonth(0m).Object).DecideAsync(account: null, order, approve: true, "admin", typed.Replace("\n", "\r\n", StringComparison.Ordinal), TestContext.Current.CancellationToken));

        Assert.Equal(typed, order.Approval.Note);
    }

    [Fact]
    public async Task AnApproval_SendsTheOrdersPayLink_ToABuyerWithoutAnAccount()
    {
        // Arrange: an order the store made for an email address.
        var order = new Order
        {
            ItemId = "order-1",
            OrderNumber = "261020-APPRV3",
            CustomerEmail = "buyer@example.com",
            Status = OrderStatus.Draft,
            Approval = new OrderApproval { Status = OrderApprovalStatus.Pending },
        };
        var emails = new RecordingCommerceEmailSender();

        // Act
        await Approvals(PaidThisMonth(0m).Object, emails).DecideAsync(account: null, order, approve: true, "admin", null, TestContext.Current.CancellationToken);

        // Assert
        var (_, content) = Assert.Single(emails.Sent);

        Assert.Contains("admin approved order 261020-APPRV3. Open its pay link to pay it.", content.Text);
        Assert.Contains("https://store.example/pay", content.Text);
        Assert.Contains("https://store.example/pay", content.Html);
    }

    /// <summary>
    /// The order's buyer is told a decision, at the order's email or their own, and so is a buyer who asked for an order that
    /// isn't theirs, with its pay link.
    /// </summary>
    [Theory]
    [InlineData("buyer-1", null, false, "one@fabrikam.example: Pay it from your orders")]
    [InlineData("buyer-1", "order@fabrikam.example", false, "order@fabrikam.example: Pay it from your orders")]
    [InlineData("buyer-2", "order@fabrikam.example", false, "order@fabrikam.example: Pay it from your orders|two@fabrikam.example: Sign in and open its pay link")]
    [InlineData("buyer-2", "someone@example.com", true, "two@fabrikam.example: Sign in and open its pay link")]
    public async Task AnApprovalsDecision_IsEmailedToTheBuyer_AndToWhoAsked(string askedBy, string orderEmail, bool isForPayersAccount, string expected)
    {
        // Arrange
        var account = TestB2BAccounts.Create(members:
        [
            new AccountMember { UserId = "buyer-1", Email = "one@fabrikam.example", Role = AccountMemberRole.Member },
            new AccountMember { UserId = "buyer-2", Email = "two@fabrikam.example", Role = AccountMemberRole.Member },
        ]);
        var order = new Order
        {
            ItemId = "order-1",
            OrderNumber = "261020-APPRV4",
            UserId = "buyer-1",
            CustomerEmail = orderEmail,
            Status = OrderStatus.Draft,
            AccountId = account.AccountId,
            PayersAccount = isForPayersAccount ? new OrderPayersAccount() : null,
            Approval = new OrderApproval { Status = OrderApprovalStatus.Pending, CheckoutSessionId = "session-of-" + askedBy },
        };
        var emails = new RecordingCommerceEmailSender();

        // Act
        await Approvals(PaidThisMonth(0m).Object, emails).DecideAsync(account, order, approve: true, "admin", null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected.Split('|').Length, emails.Sent.Count);
        Assert.All(expected.Split('|').Zip(emails.Sent), pair =>
        {
            var parts = pair.First.Split(": ");

            Assert.Equal(parts[0], pair.Second.Email.To);
            Assert.Contains(parts[1], pair.Second.Content.Text);
        });
    }

    [Theory]
    [InlineData(true, "Order 261020-APPRV5 was approved. Open its pay link to pay it.")]
    [InlineData(false, "Order 261020-APPRV5 was rejected.")]
    public async Task ADecision_IsEmailedWithoutItsNote_ToABuyerTheAccountDoesntHave(bool approve, string expected)
    {
        // Arrange
        var order = new Order
        {
            ItemId = "order-1",
            OrderNumber = "261020-APPRV5",
            CustomerEmail = "someone@example.com",
            Status = OrderStatus.Draft,
            Approval = new OrderApproval { Status = OrderApprovalStatus.Pending, HidesReasonFromBuyer = true },
        };
        var emails = new RecordingCommerceEmailSender();

        // Act
        await Approvals(PaidThisMonth(0m).Object, emails).DecideAsync(account: null, order, approve, "the-admin", "the budget is spent", TestContext.Current.CancellationToken);

        // Assert
        var (_, content) = Assert.Single(emails.Sent);

        Assert.Contains(expected, content.Text);
        Assert.DoesNotContain("the-admin", content.Text + content.Html);
        Assert.DoesNotContain("the budget is spent", content.Text + content.Html);
    }

    [Fact]
    public async Task ASaleAtARegister_IsntABusinessOrder_EvenWhenTheCashierBuysForOne()
    {
        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(new Order { ItemId = "order-1", Channel = OrderChannels.PointOfSale });

        var step = new B2BCheckoutStepService(B2BAccounts(Account(new AccountTerms())), orders.Object, Approvals(orders.Object), new PassThroughStringLocalizer<B2BCheckoutStepService>());

        Assert.Null(await step.GetB2BAccountAsync(Flow().Session, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Issue #1802: the store can return orders that committed nothing along with the ones that did, so the budget reads
    /// all of an account's unpaid orders, however many there are.
    /// </summary>
    [Fact]
    public async Task TheBudget_CountsAHeldOrder_BehindAThousandOpenOnes()
    {
        // Arrange
        var held = new Order { ItemId = "held", Status = OrderStatus.AwaitingPayment, BudgetHold = new OrderBudgetHold { Amount = 40m, Currency = "USD", HeldUtc = DateTime.UtcNow } };
        Order[] unpaid = [.. Enumerable.Range(1, 1000).Select(number => new Order { ItemId = $"open-{number}", Status = OrderStatus.Draft }), held];
        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.PageAsync(It.IsAny<OrderQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrderQuery query, int skip, int take, CancellationToken _) =>
                query.Statuses.Contains(OrderStatus.Paid) ? (0, []) : (unpaid.Length, unpaid.Skip(skip).Take(take).ToArray()));

        // Act
        var spent = await Approvals(orders.Object).GetSpentThisMonthAsync(Account(new AccountTerms()), "USD", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(40m, spent.Amount);
    }

    private static Mock<IOrderStore> PaidThisMonth(decimal total)
    {
        var orders = new Mock<IOrderStore>();
        IReadOnlyList<Order> paid = total > 0m ? [new Order { ItemId = "paid-1", Currency = "USD", Subtotal = total, Total = total, Status = OrderStatus.Paid }] : [];
        orders.Setup(store => store.PageAsync(It.IsAny<OrderQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrderQuery query, int _, int _, CancellationToken _) =>
                query.Statuses.Contains(OrderStatus.Paid) ? (paid.Count, paid) : (0, Array.Empty<Order>()));

        return orders;
    }

    private static ILiveCheckoutLookup Checkouts()
    {
        var checkouts = new Mock<ILiveCheckoutLookup>();

        // No checkout ended, which the lookup answers with an empty list.
        checkouts.Setup(lookup => lookup.ListEndedSessionIdsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        checkouts.Setup(lookup => lookup.FindOwnerIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string id, CancellationToken _) => id?.Replace("session-of-", string.Empty, StringComparison.Ordinal));

        return checkouts.Object;
    }

    private static B2BApprovalService Approvals(IOrderStore orders, ICommerceEmailSender emailSender = null)
    {
        var orderService = new Mock<IOrderService>();
        orderService.Setup(service => service.CancelAsync(It.IsAny<Order>(), It.IsAny<OrderCancelReason>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var clock = new Mock<global::OrchardCore.Modules.IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(DateTime.UtcNow);

        return new B2BApprovalService(
            orders,
            orderService.Object,
            SiteService(),
            emailSender ?? CommerceEmailSenders.Create(new ServiceCollection().BuildServiceProvider()),
            clock.Object,
            new PassThroughStringLocalizer<B2BApprovalService>(),
            Mock.Of<IShopperCurrency>(),
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<LinkGenerator>(),
            Checkouts(),
            new KeptOrderMoneyService(Mock.Of<ITransactionStore>(), Mock.Of<IPaymentAttemptStore>(), Mock.Of<ICheckoutTenderLedger>(), []),
            Mock.Of<IOrderLinkService>(links => links.CreatePayUrlAsync(It.IsAny<Order>()) == Task.FromResult("https://store.example/pay")));
    }

    private static ISiteService SiteService()
    {
        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<CheckoutSettings>()).Returns(new CheckoutSettings { Currency = "USD" });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return siteService.Object;
    }

    private static B2BAccount Account(AccountTerms terms)
        => TestB2BAccounts.Create(configure: part => part.Terms = terms, members: [new AccountMember { UserId = BuyerId, Role = AccountMemberRole.Admin }]);

    private static CheckoutFlow Flow(string ownerId = BuyerId)
        => new(new CheckoutSession
        {
            SessionId = "session-1",
            OwnerId = ownerId,
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = "order-1",
        });

    private static B2BAccountService B2BAccounts(B2BAccount account, string userId = BuyerId)
    {
        var store = new Mock<IB2BAccountStore>();
        store.Setup(value => value.FindByBuyerAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(account);
        store.Setup(value => value.FindByIdAsync(account.AccountId, It.IsAny<CancellationToken>())).ReturnsAsync(account);

        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test")) };

        return new B2BAccountService(store.Object, new HttpContextAccessor { HttpContext = httpContext });
    }

    [Fact]
    public async Task WhatAnAccountOwes_IsItsOutstandingTermsInvoices_WhoeverOfItsBuyersPlacedTheOrder()
    {
        // Arrange - one invoice is for a buyer who has since left the account; it is still the account's.
        var account = Account(new AccountTerms { NetDays = 30 });
        var transactions = new Mock<ITransactionStore>();
        transactions.Setup(value => value.GetByParentReferenceAsync(AccountsConstants.ReferenceTypes.Account, account.AccountId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                Invoice(100m, CrestApps.OrchardCore.Transactions.Models.TransactionStatus.Outstanding, ownerId: "former-buyer", createdUtc: new DateTime(2026, 10, 1)),
                Invoice(40m, CrestApps.OrchardCore.Transactions.Models.TransactionStatus.PartiallyPaid, paid: 15m, createdUtc: new DateTime(2026, 10, 5)),
                Invoice(70m, CrestApps.OrchardCore.Transactions.Models.TransactionStatus.Paid, paid: 70m),
                Invoice(30m, CrestApps.OrchardCore.Transactions.Models.TransactionStatus.Outstanding, currency: "EUR"),
                Invoice(25m, CrestApps.OrchardCore.Transactions.Models.TransactionStatus.Outstanding, source: "subscription"),
            ]);

        var terms = CreateTerms(account, transactions.Object);

        // Act
        var (owed, currency) = await terms.GetOwedAsync(account, TestContext.Current.CancellationToken);
        var invoices = await terms.ListInvoicesAsync(account, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("USD", currency);
        Assert.Equal(125m, owed);
        Assert.Equal(4, invoices.Count);
        Assert.Equal(40m, invoices[0].TotalAmount);
    }

    [Fact]
    public async Task ABuyerShipsToTheAccountsLocations_OnceEach_WithTheAccountsNameShownOnce()
    {
        // Arrange - one location has no street to ship to; another was saved with the name as both recipient and company.
        var account = TestB2BAccounts.Create(
            configure: part => part.Terms = new AccountTerms(),
            members: [new AccountMember { UserId = BuyerId }],
            locations:
            [
                new AccountLocation { LocationId = "hq", Name = "Head office", Address = new CrestApps.OrchardCore.Addresses.Models.Address { Name = "Fabrikam Ltd", Company = "Fabrikam Ltd", AddressLine1 = "500 Commerce Way", City = "Reno", Region = "NV", PostalCode = "89501", Country = "US" } },
                new AccountLocation { LocationId = "empty", Name = "Somewhere", Address = new CrestApps.OrchardCore.Addresses.Models.Address { Country = "US" } },
            ]);
        var source = new AccountLocationsShippingAddressSource(B2BAccounts(account));

        // Act
        var options = await source.GetAddressesAsync(BuyerId, TestContext.Current.CancellationToken);
        var none = await new AccountLocationsShippingAddressSource(B2BAccounts(TestB2BAccounts.Create(configure: part => part.Enabled = false, members: [new AccountMember { UserId = BuyerId }]))).GetAddressesAsync(BuyerId, TestContext.Current.CancellationToken);

        // Assert
        var option = Assert.Single(options);
        Assert.Equal("account-location-hq", option.AddressId);
        Assert.Equal("Head office", option.Label);
        Assert.Equal("Fabrikam Ltd", option.Description);
        Assert.Null(option.Address.Name);
        Assert.Equal("Fabrikam Ltd", option.Address.Company);
        Assert.Equal("500 Commerce Way", option.Address.AddressLine1);
        Assert.Empty(none);
    }

    private static CrestApps.OrchardCore.Transactions.Models.Transaction Invoice(
        decimal total,
        CrestApps.OrchardCore.Transactions.Models.TransactionStatus status,
        decimal paid = 0m,
        string ownerId = BuyerId,
        string currency = "USD",
        string source = B2BAccountsConstants.TransactionSource,
        DateTime? createdUtc = null)
        => new()
        {
            ItemId = Guid.NewGuid().ToString("N"),
            Source = source,
            OwnerId = ownerId,
            Currency = currency,
            Amount = total,
            TotalAmount = total,
            AmountPaid = paid,
            Status = status,
            CreatedUtc = createdUtc ?? new DateTime(2026, 9, 1),
            ParentReferenceType = AccountsConstants.ReferenceTypes.Account,
            ParentReferenceId = "account-1",
        };

    private static AccountTermsService CreateTerms(B2BAccount account, ITransactionStore transactionStore = null)
    {
        var transactions = new Mock<ITransactionStore>();
        transactions.Setup(value => value.GetByParentReferenceAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<CheckoutSettings>()).Returns(new CheckoutSettings { Currency = "USD" });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return new AccountTermsService(transactionStore ?? transactions.Object, B2BAccounts(account), Mock.Of<IOrderStore>(), siteService.Object);
    }
}
