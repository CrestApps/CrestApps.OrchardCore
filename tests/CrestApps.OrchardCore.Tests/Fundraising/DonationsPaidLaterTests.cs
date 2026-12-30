using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Fundraising.Handlers;
using CrestApps.OrchardCore.Fundraising.Models;
using CrestApps.OrchardCore.Fundraising.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Fundraising;

/// <summary>
/// A donation is recorded, and its tax receipt sent, on the day its money arrives: a donor who chose to pay later has given
/// nothing yet.
/// </summary>
public sealed class DonationsPaidLaterTests
{
    private static readonly DateTime _ordered = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _received = new(2027, 1, 12, 9, 0, 0, DateTimeKind.Utc);

    private readonly List<Donation> _donations = [];
    private readonly List<CommerceEmail> _receipts = [];
    private DateTime _utcNow = _ordered;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADonation_IsRecordedOnce_WhenItsMoneyIsIn(bool paidLater)
    {
        // Arrange
        var handler = CreateHandler();
        var order = CreateOrder(paidLater);

        // Act
        await handler.PaidAsync(new OrderPaidContext(order), TestContext.Current.CancellationToken);
        var atTheOrder = (_donations.Count, _receipts.Count);

        if (paidLater)
        {
            _utcNow = _received;
            order.PaymentSettledUtc = _received;
            await handler.PaymentSettledAsync(new OrderPaidContext(order), TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Equal(paidLater ? (0, 0) : (1, 1), atTheOrder);
        Assert.Equal(paidLater ? _received : _ordered, Assert.Single(_donations).CreatedUtc);
        Assert.Single(_receipts);
    }

    [Theory]
    [InlineData(40, 40, 1)]
    [InlineData(100, 100, 0)]
    public async Task WhatWasRefundedWhileOwed_IsNotADonation(int refunded, int expected, int receipts)
    {
        // Arrange
        var handler = CreateHandler();
        var order = CreateOrder(paidLater: true);
        var refund = new OrderRefund { RefundId = "r1", Amount = refunded };
        order.Refunds = [refund];

        // Act
        await handler.RefundedAsync(new OrderRefundedContext(order, refund), TestContext.Current.CancellationToken);
        order.PaymentSettledUtc = _received;
        await handler.PaymentSettledAsync(new OrderPaidContext(order), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, Assert.Single(_donations).Refunded);
        Assert.Equal(receipts, _receipts.Count);
    }

    private static Order CreateOrder(bool paidLater)
        => new()
        {
            ItemId = "order-1",
            OrderNumber = "1042",
            Status = OrderStatus.Paid,
            PaymentDeferred = paidLater,
            PaidUtc = _ordered,
            Currency = "USD",
            Subtotal = 100m,
            Total = 100m,
            CustomerEmail = "ana@example.test",
            Lines = [new OrderLine { LineId = "line-1", ContentItemId = "campaign-1", Quantity = 1, UnitPrice = 100m, LineTotal = 100m }],
        };

    private DonationOrderHandler CreateHandler()
    {
        var campaign = new ContentItem { ContentItemId = "campaign-1", DisplayText = "New roof" };
        campaign.Weld(new FundraisingCampaignPart { TaxDeductible = true });
        var content = new Mock<IContentManager>();
        content.Setup(manager => manager.GetAsync("campaign-1", It.IsAny<VersionOptions>())).ReturnsAsync(campaign);

        var store = new Mock<IDonationStore>();
        store.Setup(value => value.ListByOrderAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(() => [.. _donations]);
        store.Setup(value => value.CreateAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()))
            .Callback((Donation donation, CancellationToken _) => _donations.Add(donation))
            .Returns(ValueTask.CompletedTask);

        var site = new SiteSettings();
        site.Put(new FundraisingSettings { EmailReceipts = true });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        var emails = new Mock<ICommerceEmailSender>();
        emails.Setup(sender => sender.SendAsync(It.IsAny<CommerceEmail>(), It.IsAny<Func<CancellationToken, Task<CommerceEmailContent>>>(), It.IsAny<CancellationToken>()))
            .Callback((CommerceEmail email, Func<CancellationToken, Task<CommerceEmailContent>> _, CancellationToken _) => _receipts.Add(email))
            .ReturnsAsync(true);

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(() => _utcNow);

        return new DonationOrderHandler(new DonationService(
            store.Object,
            content.Object,
            siteService.Object,
            emails.Object,
            HtmlEncoder.Default,
            clock.Object,
            new FixedOffsetLocalClock(() => _utcNow, TimeSpan.Zero),
            new PassThroughStringLocalizer<DonationService>(),
            new ProductOwnShopperCurrency()));
    }
}
