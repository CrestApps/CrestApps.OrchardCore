using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using LoadState = Microsoft.Playwright.LoadState;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// A store in a tenant of its own where a customer starts one checkout an hour, and joins one waitlist, so a journey
/// reaches the limit with its second press. It sells the products of the store sample, tours with a full date, a room the
/// store confirms first, and a monthly plan, recommends a bag with a cap, and takes quote requests.
/// </summary>
internal sealed class CheckoutLimitStore
{
    /// <summary>
    /// The path of a product of the store sample.
    /// </summary>
    public const string ProductPath = "shop/contoso-tote-bag";

    /// <summary>
    /// The path of a product with which the cart recommends another.
    /// </summary>
    public const string RecommendingProductPath = "shop/contoso-baseball-cap";

    /// <summary>
    /// The path of a tour with a date that is full and has a waitlist.
    /// </summary>
    public const string TourPath = "tours/alpine-lakes-tour";

    /// <summary>
    /// The path of a room whose bookings the store confirms first.
    /// </summary>
    public const string RoomPath = "rooms/lakeview-room";

    /// <summary>
    /// The path of the page a monthly plan's sign-up link opens.
    /// </summary>
    public const string PlanPath = "Subscription/Signup/" + PlanId;

    private const string BagId = "497na17k1c9avgt0k4vchbkcxa";
    private const string CapId = "4rgryp179mr10m6yvbt42xym8n";
    private const string PlanId = "4limitplan0studio00000000a";
    private const string TourId = "4bkngtour0alpinelakes0000a";
    private const string RoomId = "4bkngroom0lakeview0000000a";
    private const string ShopId = "4drqrep1n6wmsm13sys8d33xxd";

    private static readonly SemaphoreSlim _setUp = new(1, 1);
    private static CheckoutLimitStore _store;

    private readonly SiteFixture _site;
    private readonly TestTenant _tenant;

    private CheckoutLimitStore(SiteFixture site, TestTenant tenant)
    {
        _site = site;
        _tenant = tenant;
    }

    /// <summary>
    /// Gets the address of the store.
    /// </summary>
    public Uri BaseAddress => _tenant.BaseAddress;

    /// <summary>
    /// Returns the store, which is set up once for a run. Skips the calling test when it can't be.
    /// </summary>
    /// <param name="site">The site to set it up on.</param>
    public static async Task<CheckoutLimitStore> GetAsync(SiteFixture site)
    {
        if (site.SkipReason is not null)
        {
            Assert.Skip(site.SkipReason);
        }

        if (site.Host is null)
        {
            Assert.Skip("The journey sets up its store on the hosted site.");
        }

        await _setUp.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            return _store ??= await CreateAsync(site);
        }
        finally
        {
            _setUp.Release();
        }
    }

    /// <summary>
    /// Opens the store as a new customer, who has started nothing yet. The browser reaches the store from its own machine,
    /// where guests can't be told apart and aren't counted, so the customer is signed in.
    /// </summary>
    /// <param name="viewport">The viewport.</param>
    /// <returns>The page, and the customer's user name.</returns>
    public async Task<(SitePage Page, string UserName)> OpenAsCustomerAsync(Viewport viewport)
    {
        var userName = "ana" + Guid.NewGuid().ToString("N")[..8];
        await _site.Host.InTenantAsync(_tenant.Name, services => OrchardTestHost.CreateUserAsync(services, userName));

        var page = await _site.OpenAsync(BaseAddress, viewport);
        await page.SignInAsync(userName, TestSiteLogin.Password);

        // Signing in lands on the shop, whose pictures would count as failed requests if the journey left before they came.
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        return (page, userName);
    }

    /// <summary>
    /// Makes an order the store sent a buyer to pay, and returns the paths that pay it: the order's own link, which opens
    /// without an account, and the one in the account of its customer, when it has one.
    /// </summary>
    /// <param name="userName">The customer whose account has the order, or <see langword="null"/>.</param>
    public Task<(string PayLink, string AccountPayLink)> CreateOrderAsync(string userName = null)
        => _site.Host.InTenantAsync(_tenant.Name, async services =>
        {
            var user = userName is null ? null : (User)await services.GetRequiredService<IUserService>().GetUserAsync(userName);
            var now = services.GetRequiredService<IClock>().UtcNow;
            var order = new Order
            {
                OrderNumber = "LIMIT-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(),
                Status = OrderStatus.Draft,
                Channel = OrderChannels.Draft,
                Currency = "USD",
                UserId = user?.UserId,
                CustomerName = "Ana Reyes",
                CustomerEmail = user?.Email ?? "ana@example.com",
                CreatedUtc = now,
                ModifiedUtc = now,
                Invoice = new OrderInvoice { SentUtc = now, CreatedBy = "admin" },
                Lines = [new OrderLine { LineId = "1", Title = "Contoso Tote Bag", Quantity = 2, UnitPrice = 24m, LineTotal = 48m, ProductType = ProductType.Good }],
                Subtotal = 48m,
            };

            await services.GetRequiredService<IOrderStore>().CreateAsync(order, TestContext.Current.CancellationToken);

            return (GetPath(await services.GetRequiredService<IOrderLinkService>().CreatePayUrlAsync(order)), $"account/orders/{order.ItemId}/pay");
        });

    /// <summary>
    /// Makes a balance somebody without an account owes, of which they may pay a part, and returns the path of its pay link
    /// in the store.
    /// </summary>
    public Task<string> CreateTransactionPayLinkAsync()
        => _site.Host.InTenantAsync(_tenant.Name, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var transactions = services.GetRequiredService<ITransactionManager>();
            var transaction = await transactions.NewAsync(cancellationToken: cancellationToken);

            transaction.Title = "Workshop on 12 May";
            transaction.OwnerId = "guest-" + Guid.NewGuid().ToString("N");
            transaction.OwnerKind = CustomerOwnerKind.Guest;
            transaction.GuestContactName = "Ana Reyes";
            transaction.GuestContactEmail = "ana@example.com";
            transaction.Currency = "USD";
            transaction.Amount = 120m;
            transaction.TotalAmount = 120m;
            transaction.AllowPartialPayment = true;
            transaction.Status = TransactionStatus.Outstanding;
            await transactions.CreateAsync(transaction, cancellationToken);

            return GetPath(await services.GetRequiredService<ITransactionPayLinkService>().CreatePayUrlAsync(transaction, cancellationToken));
        });

    private string GetPath(string url)
        => new Uri(url).AbsolutePath[BaseAddress.AbsolutePath.Length..];

    private static async Task<CheckoutLimitStore> CreateAsync(SiteFixture site)
    {
        var name = $"L{Guid.NewGuid():N}"[..15];
        var settings = await site.Host.AddTenantAsync(name, name.ToLowerInvariant());

        settings["CrestApps_Throttling:AttemptPolicies:" + CheckoutConstants.AttemptPolicies.CheckoutStartNetwork + ":PermitLimit"] = "1";
        settings["CrestApps_Throttling:AttemptPolicies:" + BookingsConstants.WaitlistJoinAttemptPolicy + ":PermitLimit"] = "1";
        await site.Host.ShellHost.UpdateShellSettingsAsync(settings);

        var tenant = await site.Host.SetupTenantAsync(
            name,
            OrchardTestHost.BlankRecipe,
            "OrchardCore.Recipes",
            CheckoutConstants.Features.TestProvider,
            TransactionsConstants.Features.Area,
            BookingsConstants.Feature,
            SubscriptionConstants.Features.Area,
            ProductConstants.Feature.Recommendations,
            "CrestApps.OrchardCore.Products.Listing",
            "CrestApps.OrchardCore.CrestAppsTheme");

        await site.Host.InTenantAsync(name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "ProductListingStore"));
        await site.Host.InTenantAsync(name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "BookingsSample"));
        await site.Host.RunRecipeAsync(name, GetRecipe(tenant));
        await site.Host.InTenantAsync(name, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();

            await AlterAsync<BookingPart>(contentManager, TourId, part => part.Waitlist = true);
            await AlterAsync<BookingPart>(contentManager, RoomId, part => part.RequestToBook = true);
            await AlterAsync<ProductRecommendationsPart>(contentManager, CapId, part => part.CrossSellIds = [BagId]);
        });

        // The store's routes, which its links are made from, are there once it answered a request.
        using var client = await site.Host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);
        using var response = await client.GetAsync(ProductPath, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        return new CheckoutLimitStore(site, tenant);
    }

    private static async Task AlterAsync<TPart>(IContentManager contentManager, string contentItemId, Action<TPart> alter)
        where TPart : ContentPart, new()
    {
        var contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.DraftRequired);

        contentItem.Alter(alter);
        await contentManager.PublishAsync(contentItem);
    }

    private static JsonObject GetRecipe(TestTenant tenant)
        => new()
        {
            ["name"] = "CheckoutLimitStore",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "Themes", ["Site"] = "CrestApps.OrchardCore.CrestAppsTheme" },
                new JsonObject
                {
                    ["name"] = "Settings",
                    ["SiteName"] = "Contoso Store",
                    ["BaseUrl"] = tenant.BaseAddress.ToString().TrimEnd('/'),
                    ["HomeRoute"] = new JsonObject { ["Area"] = "OrchardCore.Contents", ["Controller"] = "Item", ["Action"] = "Display", ["contentItemId"] = ShopId },
                    ["OrderSettings"] = new JsonObject { ["AllowQuoteRequests"] = true },
                },

                // A date without places, which people can only wait for.
                new JsonObject
                {
                    ["name"] = "BookingDates",
                    ["Dates"] = new JsonArray(new JsonObject { ["ContentItemId"] = TourId, ["DaysFromToday"] = 140, ["Capacity"] = 0 }),
                },
                new JsonObject
                {
                    ["name"] = "ContentDefinition",
                    ["ContentTypes"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = "LimitPlan",
                        ["DisplayName"] = "Plan",
                        ["Settings"] = new JsonObject { ["ContentTypeSettings"] = new JsonObject { ["Stereotype"] = SubscriptionConstants.Stereotype } },
                        ["ContentTypePartDefinitionRecords"] = new JsonArray(Part("TitlePart"), Part("ProductPart"), Part("SubscriptionPart")),
                    }),
                },
                new JsonObject
                {
                    ["name"] = "content",
                    ["data"] = new JsonArray(new JsonObject
                    {
                        ["ContentItemId"] = PlanId,
                        ["ContentItemVersionId"] = PlanId[..^1] + "b",
                        ["ContentType"] = "LimitPlan",
                        ["DisplayText"] = "Studio Plan",
                        ["Latest"] = true,
                        ["Published"] = true,
                        ["TitlePart"] = new JsonObject { ["Title"] = "Studio Plan" },
                        ["ProductPart"] = new JsonObject { ["Price"] = 29, ["Currency"] = "USD", ["IsPurchasable"] = true },
                        ["SubscriptionPart"] = new JsonObject { ["BillingDuration"] = 1, ["DurationType"] = "Month" },
                    }),
                }),
        };

    private static JsonObject Part(string name)
        => new() { ["PartName"] = name, ["Name"] = name, ["Settings"] = new JsonObject() };
}
