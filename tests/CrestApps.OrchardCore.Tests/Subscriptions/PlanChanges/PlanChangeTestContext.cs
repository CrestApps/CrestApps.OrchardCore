using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.Core.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Locking;

namespace CrestApps.OrchardCore.Tests.Subscriptions.PlanChanges;

/// <summary>
/// A plan with four prices, an agreement on its first one, and a payment gateway that answers what a test tells it to.
/// </summary>
internal sealed class PlanChangeTestContext
{
    public const string SubscriptionId = "subscription-1";
    public const string Plan = "plan-1";
    public const string Gateway = "Gateway";

    public PlanChangeTestContext()
    {
        var plan = new ContentItem { ContentItemId = Plan, ContentItemVersionId = "v1", DisplayText = "Site", Published = true };

        plan.Apply(nameof(SubscriptionPart), new SubscriptionPart { BillingDuration = 1, DurationType = DurationType.Month });
        plan.Apply(nameof(SubscriptionEntitlementPart), new SubscriptionEntitlementPart { RoleNames = ["Member"] });
        plan.Apply(nameof(ProductPricePart), new ProductPricePart
        {
            Prices =
            [
                Price("monthly", "Monthly", 30m, BillingInterval.Month),
                Price("monthly-plus", "Monthly plus", 90m, BillingInterval.Month),
                Price("monthly-light", "Monthly light", 15m, BillingInterval.Month),
                Price("yearly", "Yearly", 300m, BillingInterval.Year),
            ],
        });
        PlanItem = plan;

        Contents.Setup(manager => manager.GetAsync(Plan)).ReturnsAsync(() => PlanItem);
        Contents.Setup(manager => manager.GetVersionAsync(It.IsAny<string>())).ReturnsAsync((string version) => PlanItem?.ContentItemVersionId == version ? PlanItem : null);
        Provider.Setup(provider => provider.Key).Returns(Gateway);
        Provider
            .Setup(provider => provider.UpdateRecurringAsync(It.IsAny<UpdateRecurringPaymentContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((UpdateRecurringPaymentContext context, CancellationToken _) =>
            {
                Asked.Add(context);

                return Answer();
            });
        Queue.Setup(queue => queue.EnqueueAsync(It.IsAny<SubscriptionPlanChangeWork>(), It.IsAny<CancellationToken>()))
            .Callback((SubscriptionPlanChangeWork work, CancellationToken _) => Queued.Add(work));
        Handler.Setup(handler => handler.ChangedAsync(It.IsAny<SubscriptionLifecycleContext>()))
            .Callback((SubscriptionLifecycleContext context) => Changes.Add(context))
            .Returns(Task.CompletedTask);

        Store = new InMemorySubscriptionStore(new Subscription
        {
            ItemId = SubscriptionId,
            OwnerId = "owner-1",
            Title = "Site - Monthly",
            ProviderKey = Gateway,
            ProviderSubscriptionId = "sub_1",
            CheckoutSessionId = "session-1",
            ObligationId = "obligation-1",
            ReferenceType = SubscriptionCheckout.ReferenceType,
            ReferenceId = Plan,
            ReferenceVersionId = "v1",
            PriceId = "monthly",
            Status = SubscriptionStatus.Active,
            Currency = "USD",
            Amount = 30m,
            BillingDuration = 1,
            DurationType = DurationType.Month,
            CyclesBilled = 1,
            CurrentPeriodStartUtc = Start,
            CurrentPeriodEndUtc = Start.AddMonths(1),
            NextBillingUtc = Start.AddMonths(1),
        });
    }

    public static DateTime Start { get; } = new(2027, 4, 1, 0, 0, 0, DateTimeKind.Utc);

    public TestClock Clock { get; } = new(Start.AddDays(10));

    public ContentItem PlanItem { get; set; }

    public InMemorySubscriptionStore Store { get; }

    public Subscription Subscription => Assert.Single(Store.Subscriptions);

    public Mock<IContentManager> Contents { get; } = new();

    public Mock<ICheckoutRecurringPaymentProvider> Provider { get; } = new();

    public Mock<ICheckoutRecurringChangePreviewProvider> Preview { get; } = new();

    public Mock<ILeasedWorkQueue<SubscriptionPlanChangeWork>> Queue { get; } = new();

    public Mock<ISubscriptionLifecycleHandler> Handler { get; } = new();

    public List<ISubscriptionPlanChangeRule> Rules { get; } = [];

    public List<UpdateRecurringPaymentContext> Asked { get; } = [];

    public List<SubscriptionPlanChangeWork> Queued { get; } = [];

    public List<SubscriptionLifecycleContext> Changes { get; } = [];

    public Func<RecurringUpdateResult> Answer { get; set; } = () => RecurringUpdateResult.Success();

    public SubscriptionPlanLedger Ledger { get; set; }

    public SubscriptionPlanChangeService Service
        => _service ??= Create();

    private SubscriptionPlanChangeService _service;

    private SubscriptionPlanChangeService Create()
    {
        var prices = new Mock<IPriceResolver>();
        prices
            .Setup(resolver => resolver.ResolveAsync(It.IsAny<ProductSnapshotContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductSnapshotContext context, CancellationToken _) =>
                context.ContentItem.TryGet<ProductPricePart>(out var part) && part.Prices.FirstOrDefault(price => price.PriceId == context.PriceId) is { } price
                    ? new PriceResult(price.Amount, price.Currency, context.Quantity, price)
                    : null);

        var session = Mock.Of<global::YesSql.ISession>();

        return new SubscriptionPlanChangeService(
            new SubscriptionManager(Store, [], NullLogger<CatalogManager<Subscription>>.Instance),
            new SubscriptionPlanCatalog(
                Contents.Object,
                Mock.Of<IContentDefinitionManager>(),
                session,
                prices.Object,
                SubscriptionRoleGrantPolicies.Create(),
                SiteServiceFactory.Create(new CheckoutSettings { Currency = "USD" }),
                Clock),
            SubscriptionTestHandlers.Plans(Contents.Object, new RoleSubscriptionEntitlementSource()),
            new SubscriptionPlanBilling([Provider.Object], Preview.Object.Key is null ? [] : [Preview.Object], new FakePaymentProviderResolver("PayLater"), Ledger),
            Rules,
            [Handler.Object],
            Queue.Object,
            new SignedTokenService(new EphemeralDataProtectionProvider(), Clock),
            new LocalLock(NullLogger<LocalLock>.Instance),
            session,
            Clock,
            NullLogger<SubscriptionPlanChangeService>.Instance);
    }

    public async Task<string> QuoteAsync(string priceId)
        => (await Service.PreviewAsync(Subscription, Plan, priceId, TestContext.Current.CancellationToken)).Token;

    private static ProductPrice Price(string id, string name, decimal amount, BillingInterval interval)
        => new() { PriceId = id, Name = name, Amount = amount, Currency = "USD", Kind = PriceKind.Recurring, Interval = interval, BillingDuration = 1, IsActive = true };
}
