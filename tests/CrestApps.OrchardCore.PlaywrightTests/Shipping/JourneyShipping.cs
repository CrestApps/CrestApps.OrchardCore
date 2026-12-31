using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PlaywrightTests.Shipping;

/// <summary>
/// What the shipping journeys need: a carrier that sells labels without an account anywhere, a shipment handler that
/// fails for the orders that ask for it, and paid orders with a shipment being packed.
/// </summary>
internal static class JourneyShipping
{
    /// <summary>
    /// The end of the number of an order whose shipments can't be shipped: the handler they are told to stops with an error.
    /// </summary>
    public const string FailsToShip = "-FAIL";

    /// <summary>
    /// A part of the number of an order whose label the carrier gives no web address for.
    /// </summary>
    public const string LabelWithoutLink = "-NOLINK";

    /// <summary>
    /// Adds the carrier and the failing handler.
    /// </summary>
    /// <param name="services">The services of a tenant.</param>
    public static IServiceCollection AddJourneyShipping(this IServiceCollection services)
    {
        services.AddSingleton<ICarrierProvider, JourneyCarrier>();
        services.AddScoped<IShipmentEventHandler, FailingShipmentHandler>();

        return services;
    }

    /// <summary>
    /// Enables Shipping, sells labels through the journeys' carrier and sets where parcels are sent from.
    /// </summary>
    /// <param name="host">The host.</param>
    public static async Task SetUpAsync(OrchardTestHost host)
    {
        await host.EnableFeaturesAsync(ShellSettings.DefaultShellName, ShippingConstants.Features.Shipping);
        await host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();

            site.Put(new CarrierProviderSettings { DefaultProviderName = JourneyCarrier.ProviderName });
            site.Put(new ShippingSettings
            {
                WeightUnit = WeightUnit.Pound,
                ShipFrom = new Address { Name = "Store", AddressLine1 = "1 Main St", City = "Portland", Region = "OR", PostalCode = "97201", Country = "US" },
            });

            await siteService.UpdateSiteSettingsAsync(site);
        });
    }

    /// <summary>
    /// Creates a paid order for one parcel, with its shipment being packed.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="orderNumber">The order's number, ending with <see cref="FailsToShip"/> for one that can't be shipped.</param>
    /// <returns>The order's and the shipment's IDs.</returns>
    public static Task<(string OrderId, string ShipmentId)> CreateOrderAsync(OrchardTestHost host, string orderNumber)
        => host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var now = services.GetRequiredService<IClock>().UtcNow;
            var order = new Order
            {
                ItemId = Guid.NewGuid().ToString("N")[..26],
                OrderNumber = orderNumber,
                Currency = "USD",
                Status = OrderStatus.Paid,
                Subtotal = 48m,
                Total = 48m,
                CustomerName = "Sam Lee",
                CustomerEmail = "sam@example.com",
                ShippingAddress = new Address { Name = "Sam Lee", AddressLine1 = "1 Pike Pl", City = "Seattle", Region = "WA", PostalCode = "98101", Country = "US" },
                FulfillmentStatus = OrderFulfillmentStatus.Unfulfilled,
                CreatedUtc = now,
                ModifiedUtc = now,
                PaidUtc = now,
                Lines = [new OrderLine { LineId = "line-1", ContentItemId = "kettle", Title = "Enamel kettle", Sku = "KET-01", Quantity = 1, UnitPrice = 48m, LineTotal = 48m, ProductType = ProductType.Good }],
            };

            await services.GetRequiredService<IOrderStore>().CreateAsync(order);

            var shipment = new Shipment
            {
                ItemId = Guid.NewGuid().ToString("N")[..26],
                OrderId = order.ItemId,
                OrderNumber = orderNumber,
                Number = 1,
                Status = ShipmentStatus.Pending,
                Lines = [new ShipmentLine { LineId = "line-1", Title = "Enamel kettle", Sku = "KET-01", Quantity = 1 }],
                CreatedUtc = now,
                ModifiedUtc = now,
            };

            await services.GetRequiredService<IShipmentStore>().CreateAsync(shipment);

            return (order.ItemId, shipment.ItemId);
        });

    /// <summary>
    /// A carrier account that exists only here: it quotes two rates and sells any of them.
    /// </summary>
    private sealed class JourneyCarrier : ICarrierProvider
    {
        public const string ProviderName = "JourneyCarrier";

        private int _sold;

        public string Name => ProviderName;

        public LocalizedString DisplayName => new(ProviderName, "Test carrier");

        public Task<bool> IsEnabledAsync()
            => Task.FromResult(true);

        public Task<CarrierQuote> QuoteAsync(CarrierShipmentRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new CarrierQuote
            {
                QuoteId = "quote-" + request.Reference,
                Rates =
                [
                    new CarrierRate { RateId = "ground", Carrier = "USPS", Service = "GroundAdvantage", Amount = 7.5m, Currency = "USD", DeliveryDays = 3 },
                    new CarrierRate { RateId = "express", Carrier = "USPS", Service = "Express", Amount = 31.2m, Currency = "USD", DeliveryDays = 1 },
                ],
            });

        public Task<CarrierLabel> BuyLabelAsync(string quoteId, string rateId, CancellationToken cancellationToken = default)
        {
            var number = 940000000000 + Interlocked.Increment(ref _sold);

            return Task.FromResult(new CarrierLabel
            {
                Carrier = "USPS",
                Service = rateId,
                Amount = rateId == "express" ? 31.2m : 7.5m,
                Currency = "USD",
                TrackingNumber = number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                TrackingUrl = "https://track.example.com/" + number,
                LabelUrl = quoteId.Contains(LabelWithoutLink, StringComparison.Ordinal) ? null : "https://labels.example.com/" + number + ".pdf",
            });
        }
    }

    /// <summary>
    /// Fails for the shipments that ask for it, as a handler of another module that can't do its work would.
    /// </summary>
    private sealed class FailingShipmentHandler : ShipmentEventHandlerBase
    {
        public override Task ShippedAsync(ShipmentContext context)
            => context.Shipment.OrderNumber?.EndsWith(FailsToShip, StringComparison.Ordinal) == true
                ? throw new InvalidOperationException("The journey asked for a shipment that can't be shipped.")
                : Task.CompletedTask;
    }
}
