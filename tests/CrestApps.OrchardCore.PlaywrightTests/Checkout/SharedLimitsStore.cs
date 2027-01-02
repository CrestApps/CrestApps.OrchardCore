using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// An online store in a tenant of its own: the store sample's products and coupons, gift cards, tours with a full date,
/// the request limits of Payment Rate Limits, and e-mail that is kept in a folder.
/// </summary>
internal sealed class SharedLimitsStore
{
    /// <summary>
    /// A coupon of the store sample.
    /// </summary>
    public const string CouponCode = "WELCOME10";

    /// <summary>
    /// The path of a product of the store sample.
    /// </summary>
    public const string ProductPath = "shop/contoso-tote-bag";

    /// <summary>
    /// The path of a tour with a date that is full and has a waitlist.
    /// </summary>
    public const string TourPath = "tours/alpine-lakes-tour";

    private const string TourId = "4bkngtour0alpinelakes0000a";
    private const string ShopId = "4drqrep1n6wmsm13sys8d33xxd";

    private static readonly SemaphoreSlim _setUp = new(1, 1);
    private static SharedLimitsStore _store;

    private readonly OrchardTestHost _host;
    private readonly TestTenant _tenant;

    private SharedLimitsStore(OrchardTestHost host, TestTenant tenant, string mailFolder)
    {
        _host = host;
        _tenant = tenant;
        MailFolder = mailFolder;
    }

    /// <summary>
    /// Gets the address of the store.
    /// </summary>
    public Uri BaseAddress => _tenant.BaseAddress;

    /// <summary>
    /// Gets the folder the store's e-mail is written to.
    /// </summary>
    public string MailFolder { get; }

    /// <summary>
    /// Returns the store, which is set up once for a run.
    /// </summary>
    /// <param name="host">The host.</param>
    public static async Task<SharedLimitsStore> GetAsync(OrchardTestHost host)
    {
        await _setUp.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            return _store ??= await CreateAsync(host);
        }
        finally
        {
            _setUp.Release();
        }
    }

    /// <summary>
    /// Makes a gift card and returns its code.
    /// </summary>
    /// <param name="balance">What is on it.</param>
    public Task<string> CreateGiftCardAsync(decimal balance)
        => _host.InTenantAsync(_tenant.Name, async services =>
        {
            var code = GiftCardCodes.Generate();

            await services.GetRequiredService<IGiftCardStore>().CreateAsync(
                new GiftCard { Code = code, InitialValue = balance, Balance = balance, Currency = "USD", IsEnabled = true },
                TestContext.Current.CancellationToken);

            return code;
        });

    /// <summary>
    /// Makes a balance somebody without an account owes, and returns the path of its pay link in the store.
    /// </summary>
    /// <param name="title">What is owed for.</param>
    public Task<string> CreatePayLinkAsync(string title)
        => _host.InTenantAsync(_tenant.Name, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var transactions = services.GetRequiredService<ITransactionManager>();
            var transaction = await transactions.NewAsync(cancellationToken: cancellationToken);

            transaction.Title = title;
            transaction.OwnerId = "guest-" + Guid.NewGuid().ToString("N");
            transaction.OwnerKind = CustomerOwnerKind.Guest;
            transaction.GuestContactName = "Ana Reyes";
            transaction.GuestContactEmail = "ana@example.com";
            transaction.Currency = "USD";
            transaction.Amount = 120m;
            transaction.TotalAmount = 120m;
            transaction.Status = TransactionStatus.Outstanding;
            await transactions.CreateAsync(transaction, cancellationToken);

            var url = new Uri(await services.GetRequiredService<ITransactionPayLinkService>().CreatePayUrlAsync(transaction, cancellationToken));

            return url.AbsolutePath[(BaseAddress.AbsolutePath.Length)..];
        });

    private static async Task<SharedLimitsStore> CreateAsync(OrchardTestHost host)
    {
        var tenant = await host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            "OrchardCore.Recipes",
            "OrchardCore.Diagnostics",
            "OrchardCore.Email.Smtp",
            "OrchardCore.Users.Registration",
            CheckoutConstants.Features.TestProvider,
            CheckoutConstants.Features.RateLimits,
            OrderConstants.Features.GiftCards,
            TransactionsConstants.Features.Area,
            BookingsConstants.Feature,
            "CrestApps.OrchardCore.Products.Listing",
            "CrestApps.OrchardCore.CrestAppsTheme");

        // The folder an SMTP setting names is under the tenant's own.
        var mailFolder = Path.Combine(host.ContentRootPath, "Sites", tenant.Name, "Emails", "sent");

        await host.InTenantAsync(tenant.Name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "ProductListingStore"));
        await host.InTenantAsync(tenant.Name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "BookingsSample"));
        await host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "SharedLimitsStore",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "Themes", ["Site"] = "CrestApps.OrchardCore.CrestAppsTheme" },
                new JsonObject
                {
                    ["name"] = "Settings",
                    ["SiteName"] = "Contoso Store",
                    ["BaseUrl"] = tenant.BaseAddress.ToString().TrimEnd('/'),
                    ["HomeRoute"] = new JsonObject { ["Area"] = "OrchardCore.Contents", ["Controller"] = "Item", ["Action"] = "Display", ["contentItemId"] = ShopId },
                    ["EmailSettings"] = new JsonObject { ["DefaultProviderName"] = "SMTP" },
                    ["SmtpSettings"] = new JsonObject
                    {
                        ["IsEnabled"] = true,
                        ["DefaultSender"] = "store@example.com",
                        ["Host"] = "localhost",
                        ["DeliveryMethod"] = "SpecifiedPickupDirectory",
                        ["PickupDirectoryLocation"] = "sent",
                    },
                },

                // A date without places, which people can only wait for.
                new JsonObject
                {
                    ["name"] = "BookingDates",
                    ["Dates"] = new JsonArray(new JsonObject { ["ContentItemId"] = TourId, ["DaysFromToday"] = 140, ["Capacity"] = 0 }),
                }),
        });
        await host.InTenantAsync(tenant.Name, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var tour = await contentManager.GetAsync(TourId, VersionOptions.DraftRequired);

            tour.Alter<BookingPart>(part => part.Waitlist = true);
            await contentManager.PublishAsync(tour);
        });

        // The store's routes, which its links are made from, are there once it answered a request.
        using var client = await host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);
        using var response = await client.GetAsync(ProductPath, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        return new SharedLimitsStore(host, tenant, mailFolder);
    }
}
