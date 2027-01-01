using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// What an <see cref="OrderCurrencyService"/> reads an order's currency from, and where it leaves its notes and issues: a store
/// that bills in CAD, with a blanket priced in EUR a day before the orders are made, and another product changed after.
/// </summary>
internal sealed class OrderCurrencyFixture
{
    public const string StoreCurrency = "CAD";
    public const string ProductCurrency = "EUR";

    public static readonly DateTime OrderedUtc = new(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// When the store is updated, a month after the order was made.
    /// </summary>
    public static readonly DateTime Now = OrderedUtc.AddDays(30);

    private readonly LocalLock _lock = new(NullLogger<LocalLock>.Instance);
    private readonly Mock<IContentManager> _contentManager = new();
    private readonly Mock<IContentDefinitionManager> _contentDefinitions = new();
    private readonly CheckoutSettings _settings = new() { Currency = StoreCurrency };

    public OrderCurrencyFixture()
    {
        AddProduct("blanket", part => part.Currency = ProductCurrency);
        AddProduct("changed", part => part.Currency = ProductCurrency, OrderedUtc.AddMinutes(1));
        _contentDefinitions
            .Setup(manager => manager.GetTypeDefinitionAsync("Product"))
            .ReturnsAsync(() => new ContentTypeDefinitionBuilder()
                .WithName("Product")
                .WithPart(nameof(ProductPart), part => part.WithSettings(new ProductPartSettings { DefaultCurrency = TypeCurrency }))
                .Build());
    }

    public InMemoryPaymentAttemptStore Payments { get; } = new();

    public InMemoryCheckoutSessionStore Checkouts { get; } = new();

    public InMemoryTimelineService Timeline { get; } = new();

    public List<PaymentIssue> Issues { get; } = [];

    public Mock<IOrderStore> Orders { get; } = new();

    /// <summary>
    /// Gets or sets the currency the products' type gives those that name none.
    /// </summary>
    public string TypeCurrency { get; set; }

    /// <summary>
    /// Gets or sets the currency of the invoice or estimate another module made for the order, if it made one.
    /// </summary>
    public string DocumentCurrency { get; set; }

    /// <summary>
    /// Gets the content manager, for a test that does something while a product is read.
    /// </summary>
    public Mock<IContentManager> ContentManager
        => _contentManager;

    public void SetStoreCurrency(string currency)
        => _settings.Currency = currency;

    public ContentItem AddProduct(string id, Action<ProductPart> setup, DateTime? modifiedUtc = null)
    {
        var part = new ProductPart { Price = 20m };
        setup(part);

        var product = new ContentItem { ContentItemId = id, ContentItemVersionId = id + "-v1", ContentType = "Product", ModifiedUtc = modifiedUtc ?? OrderedUtc.AddDays(-1) };
        product.Weld(part);
        _contentManager.Setup(manager => manager.GetVersionAsync(id + "-v1")).ReturnsAsync(product);
        _contentManager.Setup(manager => manager.GetAsync(id, VersionOptions.Published)).ReturnsAsync(product);

        return product;
    }

    /// <summary>
    /// Adds a payment of the order. One that is settling is pending, and may take the money without the buyer doing more.
    /// </summary>
    public async Task AddPaymentAsync(string currency, PaymentAttemptState state = PaymentAttemptState.Succeeded, string sessionId = "checkout-1", bool isSettling = false)
        => await Payments.CreateAsync(new PaymentAttempt
        {
            SessionId = sessionId,
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = "order-1",
            Currency = currency,
            State = isSettling ? PaymentAttemptState.Pending : state,
            SettlingUtc = isSettling ? Now : null,
        });

    public CheckoutSession AddCheckout(string billed, string sessionId = "checkout-1")
    {
        var checkout = new CheckoutSession { SessionId = sessionId, ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = "order-1", Status = CheckoutSessionStatus.Pending };

        if (billed is not null)
        {
            checkout.Put(new CheckoutInvoice { Currency = billed });
        }

        Checkouts.Seed(checkout);

        return checkout;
    }

    /// <summary>
    /// An order staff made for a buyer, stored without a currency.
    /// </summary>
    public static Order NewOrder(OrderStatus status = OrderStatus.Draft, string product = "blanket", string itemId = "order-1")
        => new()
        {
            ItemId = itemId,
            OrderNumber = itemId,
            Status = status,
            Invoice = new OrderInvoice { SentUtc = OrderedUtc },
            CheckoutSessionId = status is OrderStatus.Draft ? null : "checkout-1",
            PaidUtc = status == OrderStatus.Paid ? OrderedUtc.AddHours(1) : null,
            CreatedUtc = OrderedUtc,
            Lines = [NewLine(product)],
            Subtotal = 20m,
        };

    public static OrderLine NewLine(string product)
        => new() { LineId = "line-" + product, ContentItemId = product, ContentItemVersionId = product + "-v1", Quantity = 1, UnitPrice = 20m, LineTotal = 20m };

    public OrderCurrencyService Create()
    {
        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<CheckoutSettings>()).Returns(_settings);

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return new OrderCurrencyService(
            Payments,
            Checkouts,
            new OrderLineCurrencies(_contentManager.Object, _contentDefinitions.Object, NullLogger<OrderLineCurrencies>.Instance),
            siteService.Object,
            Timeline,
            Orders.Object,
            CreateDocumentSenders(),
            new TestClock(Now),
            CreateIssues(),
            NullLogger<OrderCurrencyService>.Instance,
            new PassThroughStringLocalizer<OrderCurrencyService>());
    }

    public OrderCurrencyIssues CreateIssues()
    {
        var recorder = new Mock<IPaymentIssueRecorder>();
        recorder
            .Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) =>
            {
                issue.CreatedUtc = Now;
                Issues.Add(issue);
            })
            .ReturnsAsync(true);

        var issues = new Mock<IPaymentIssueStore>();
        issues
            .Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(Issues.Find(issue => issue.ItemId == id)));

        return new OrderCurrencyIssues(
            CreateDocumentSenders(),
            Orders.Object,
            _lock,
            Mock.Of<ISession>(),
            new TestClock(Now),
            NullLogger<OrderCurrencyIssues>.Instance,
            new PassThroughStringLocalizer<OrderCurrencyIssues>(),
            recorder.Object,
            issues.Object);
    }

    private Lazy<IEnumerable<IOrderDocumentSender>> CreateDocumentSenders()
    {
        var documents = new Mock<IOrderDocumentSender>();
        documents
            .Setup(sender => sender.GetCurrencyAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => DocumentCurrency);

        return new Lazy<IEnumerable<IOrderDocumentSender>>(() => [documents.Object]);
    }
}
