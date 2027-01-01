using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Products.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.ReferenceCompany.Layers;

/// <summary>
/// The store: products, stock and purchase orders, the orders of six months with their refunds and returns, gift cards and
/// coupons. Everything happens in the order it happened, each step at its own time, through the same services the store uses.
/// </summary>
internal sealed class SalesLayer : ReferenceLayer
{
    private const string ProductType = "Product";
    private const string Actor = "Marisol Vega";

    private static readonly DateTime _openingDay = new(2026, 5, 1, 9, 0, 0, DateTimeKind.Unspecified);

    public override string Name => ReferenceLayers.Sales;

    public override IReadOnlyList<string> Features =>
    [
        "OrchardCore.ContentFields",
        "OrchardCore.Html",
        "OrchardCore.Title",
        ProductConstants.Feature.ModuleId,
        InventoryConstants.Features.Inventory,
        InventoryConstants.Features.PurchaseOrders,
        CheckoutConstants.Features.Area,
        CheckoutConstants.Features.TestProvider,
        OrderConstants.Features.Orders,
        OrderConstants.Features.Returns,
        OrderConstants.Features.GiftCards,
    ];

    public override async Task SeedAsync(ReferenceSeedContext context)
    {
        var tables = context.Tables;

        context.MoveTo(_openingDay);

        await context.RunStepsAsync(
            CreateProductType(),
            new JsonObject
            {
                ["name"] = "Content",
                ["data"] = ReferenceSeedContext.Array(tables["products"].Select(row => CreateProduct(row, tables))),
            });

        await context.RunStepsAsync(
            new JsonObject
            {
                ["name"] = "StockLocations",
                ["Locations"] = ReferenceSeedContext.Array(tables["stock-locations"].Select(row => new JsonObject
                {
                    ["ItemId"] = GetLocationId(row.Key),
                    ["Name"] = row["name"],
                    ["Address"] = row["address"],
                    ["Position"] = row.Integer("position"),
                    ["ShowToShoppers"] = row.Key == "showroom",
                })),
            },
            new JsonObject
            {
                ["name"] = CheckoutConstants.CouponsRecipeStep,
                ["Coupons"] = ReferenceSeedContext.Array(tables["coupons"].Select(CreateCoupon)),
            });

        await context.InTenantAsync(services => CountStockAsync(services, tables));

        // A stable sort: what happened at the same minute stays in the order of the tables.
        foreach (var (time, step) in GetHistory(tables).OrderBy(entry => entry.Time))
        {
            context.MoveTo(time);
            await context.InTenantAsync(step);
        }

        context.MoveTo(context.Options.Moment);

        // The checkouts nobody finished let go of what they held, as the background task does every few minutes.
        await context.InTenantAsync(services => services.GetRequiredService<IInventoryService>().ReleaseExpiredAsync(1000));
    }

    public override async Task ReadStateAsync(IServiceProvider services, CompanyState state)
    {
        foreach (var product in await services.ReadContentAsync(ProductType))
        {
            var part = product.GetOrCreate<ProductPart>();

            state.Add("products", product.ContentItemId, new
            {
                Title = product.DisplayText,
                part.Sku,
                part.Price,
                part.Currency,
                part.IsPurchasable,
                Details = product.Json(ProductType),
                Description = product.Json("HtmlBodyPart", "Html"),
            });
        }

        foreach (var item in await services.ReadDocumentsAsync<StockItem>(InventoryConstants.CollectionName))
        {
            item.NormalizeLevels();

            state.Add("stock", item.ContentItemId, new
            {
                item.Sku,
                item.OnHand,
                item.Reserved,
                item.LowStockThreshold,
                item.Archived,
                Levels = item.Levels.Where(level => level.OnHand != 0 || level.Reserved != 0).OrderBy(level => level.LocationId, StringComparer.Ordinal).Select(level => new { level.LocationId, level.OnHand, level.Reserved }),
            });
        }

        foreach (var order in await services.ReadDocumentsAsync<PurchaseOrder>(InventoryConstants.CollectionName))
        {
            state.Add("purchaseOrders", order.ItemId, new
            {
                order.Number,
                order.Supplier,
                order.SupplierEmail,
                order.LocationId,
                order.Currency,
                Status = order.Status.ToString(),
                order.Note,
                order.ExpectedUtc,
                order.OrderedUtc,
                order.ReceivedUtc,
                Lines = order.Lines.Select(line => new { line.Sku, line.Ordered, line.Received, line.UnitCost }),
            });
        }

        var operations = services.GetRequiredService<IOrderOperationsService>();

        foreach (var order in await services.ReadDocumentsAsync<Order>(OrderConstants.CollectionName))
        {
            var money = await operations.GetMoneyAsync(order);

            state.Add("orders", order.ItemId, new
            {
                order.OrderNumber,
                order.CustomerId,
                order.CustomerEmail,
                order.Currency,
                Status = order.Status.ToString(),
                CancelReason = order.CancelReason?.ToString(),
                order.Subtotal,
                Discount = order.DiscountTotal,
                order.Total,
                Tendered = order.Tenders.Sum(tender => tender.Amount),
                order.RefundedAmount,
                money.Refundable,
                money.Outstanding,
                order.CreatedUtc,
                order.PaidUtc,
                Lines = order.Lines.Select(line => new { line.Sku, line.Title, line.Quantity, line.UnitPrice, line.LineTotal }),
                Refunds = order.Refunds.Select(refund => new { refund.Amount, refund.Reason, refund.CreatedUtc }),
            });
        }

        foreach (var orderReturn in await services.ReadDocumentsAsync<OrderReturn>(OrderConstants.CollectionName))
        {
            // A return gets its id from the service that takes the request, so its number names it here.
            state.Add("orderReturns", orderReturn.Number, new
            {
                orderReturn.OrderId,
                Status = orderReturn.Status.ToString(),
                Resolution = orderReturn.Resolution.ToString(),
                orderReturn.RefundedAmount,
                orderReturn.Comment,
                orderReturn.StoreMessage,
                orderReturn.CreatedUtc,
                orderReturn.ClosedUtc,
                Lines = orderReturn.Lines.Select(line => new { line.Sku, line.Quantity, line.UnitPrice, line.Reason, line.Restocked }),
            });
        }

        foreach (var card in await services.ReadDocumentsAsync<GiftCard>(OrderConstants.CollectionName))
        {
            state.Add("giftCards", card.ItemId, new { card.Code, card.InitialValue, card.Balance, card.Currency, card.IsEnabled, card.ExpiresUtc, card.RecipientEmail, card.Note });
        }

        foreach (var coupon in await services.ReadDocumentsAsync<Coupon>(CheckoutConstants.CouponCollectionName))
        {
            state.Add("coupons", coupon.Code, new
            {
                Kind = coupon.Kind.ToString(),
                coupon.Percentage,
                coupon.Amount,
                coupon.Currency,
                coupon.IsEnabled,
                coupon.StartsUtc,
                coupon.EndsUtc,
                coupon.MinimumAmount,
                coupon.MaxRedemptions,
                coupon.RedemptionCount,
            });
        }
    }

    private static string GetLocationId(string key)
        => key == "main" ? InventoryConstants.DefaultLocationId : ReferenceId.For("stock-location", key);

    private static JsonObject CreateProductType()
        => new()
        {
            ["name"] = "ContentDefinition",
            ["ContentTypes"] = new JsonArray(new JsonObject
            {
                ["Name"] = ProductType,
                ["DisplayName"] = "Product",
                ["Settings"] = new JsonObject
                {
                    ["ContentTypeSettings"] = new JsonObject { ["Creatable"] = true, ["Listable"] = true, ["Draftable"] = true, ["Versionable"] = true, ["Securable"] = true },
                },
                ["ContentTypePartDefinitionRecords"] = new JsonArray(
                    CreatePart("TitlePart", 0),
                    CreatePart("ProductPart", 1, ("ProductPartSettings", new JsonObject
                    {
                        ["Type"] = "Good",
                        ["DefaultCurrency"] = "USD",
                        ["SalesMode"] = "Purchasable",
                        ["PriceDisplay"] = "Show",
                    })),
                    CreatePart("InventoryPart", 2),
                    CreatePart(ProductType, 3),
                    CreatePart("HtmlBodyPart", 4)),
            }),
            ["ContentParts"] = new JsonArray(new JsonObject
            {
                ["Name"] = ProductType,
                ["Settings"] = new JsonObject(),
                ["ContentPartFieldDefinitionRecords"] = new JsonArray(
                    CreateField("TextField", "Supplier", "Supplier", 0),
                    CreateField("NumericField", "SupplierPack", "Units per supplier pack", 1),
                    CreateField("NumericField", "SupplierMinimum", "Supplier's minimum order, in units", 2),
                    CreateField("NumericField", "UnitCost", "Unit cost", 3, ("NumericFieldSettings", new JsonObject { ["Scale"] = 2 })),
                    CreateField("BooleanField", "Discontinued", "Discontinued", 4)),
            }),
        };

    private static JsonObject CreatePart(string name, int position, params (string Name, JsonObject Value)[] settings)
        => new()
        {
            ["PartName"] = name,
            ["Name"] = name,
            ["Settings"] = CreateSettings("ContentTypePartSettings", new JsonObject { ["Position"] = Invariant(position) }, settings),
        };

    private static JsonObject CreateField(string type, string name, string displayName, int position, params (string Name, JsonObject Value)[] settings)
        => new()
        {
            ["FieldName"] = type,
            ["Name"] = name,
            ["Settings"] = CreateSettings("ContentPartFieldSettings", new JsonObject { ["DisplayName"] = displayName, ["Position"] = Invariant(position) }, settings),
        };

    private static JsonObject CreateSettings(string name, JsonObject value, (string Name, JsonObject Value)[] more)
    {
        var settings = new JsonObject { [name] = value };

        foreach (var (key, other) in more)
        {
            settings[key] = other;
        }

        return settings;
    }

    private static string Invariant(int value)
        => value.ToString(CultureInfo.InvariantCulture);

    private static JsonObject CreateProduct(ReferenceRow row, ReferenceTables tables)
        => CoreLayer.CreateContent("product", row.Key, ProductType, row["title"], new JsonObject
        {
            ["ProductPart"] = new JsonObject
            {
                ["Price"] = row.Number("price"),
                ["Currency"] = row["currency"],
                ["Sku"] = row["sku"],
                ["IsPurchasable"] = true,
            },
            ["InventoryPart"] = new JsonObject
            {
                ["TrackInventory"] = row["type"] == "Good",
                ["LowStockThreshold"] = row["lowStockThreshold"] is null ? null : row.Integer("lowStockThreshold"),
            },
            [ProductType] = new JsonObject
            {
                ["Supplier"] = new JsonObject { ["Text"] = row["supplier"] is { } supplier ? tables.Find("suppliers", supplier)["name"] : null },
                ["SupplierPack"] = new JsonObject { ["Value"] = row.NumberOrNull("supplierPack") },
                ["SupplierMinimum"] = new JsonObject { ["Value"] = row.NumberOrNull("supplierMinimum") },
                ["UnitCost"] = new JsonObject { ["Value"] = row.NumberOrNull("cost") },
                ["Discontinued"] = new JsonObject { ["Value"] = row.Flag("discontinued") },
            },
            ["HtmlBodyPart"] = new JsonObject { ["Html"] = row["description"] is { } description ? $"<p>{System.Net.WebUtility.HtmlEncode(description)}</p>" : null },
        });

    private static JsonObject CreateCoupon(ReferenceRow row)
        => new()
        {
            ["Code"] = row["code"],
            ["Description"] = row["description"],
            ["Kind"] = row["kind"],
            ["Percentage"] = row.Number("percentage"),
            ["Amount"] = row.Number("amount"),
            ["Currency"] = row["currency"],
            ["IsEnabled"] = row.Flag("enabled"),
            ["MinimumAmount"] = row.NumberOrNull("minimumAmount"),
            ["StartsUtc"] = row.Date("startsOn") is { } starts ? ReferenceSeedContext.ToUtc(starts.ToDateTime(TimeOnly.MinValue)) : null,

            // The last day counts in full.
            ["EndsUtc"] = row.Date("endsOn") is { } ends ? ReferenceSeedContext.ToUtc(ends.AddDays(1).ToDateTime(TimeOnly.MinValue)) : null,
            ["MaxRedemptions"] = row.NumberOrNull("maxRedemptions") is { } limit ? (int)limit : null,
        };

    private static async Task CountStockAsync(IServiceProvider services, ReferenceTables tables)
    {
        var items = services.GetRequiredService<IStockItemStore>();
        var inventory = services.GetRequiredService<IInventoryService>();
        var actor = new StockActor(null, Actor);

        foreach (var row in tables["products"].Where(row => row["type"] == "Good"))
        {
            var item = await items.FindAsync(ReferenceId.For("product", row.Key), variantId: null)
                ?? throw new InvalidOperationException($"The product '{row.Key}' has no stock item.");

            Check(await inventory.SetCountAsync(item.ItemId, GetLocationId("main"), row.Integer("openingMain"), "Opening count", actor), row);
            Check(await inventory.SetCountAsync(item.ItemId, GetLocationId("showroom"), row.Integer("openingShowroom"), "Opening count", actor), row);
        }

        static void Check(StockChangeResult result, ReferenceRow row)
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"The stock of '{row.Key}' could not be counted: {result.Error}.");
            }
        }
    }

    private static IEnumerable<(DateTime Time, Func<IServiceProvider, Task> Step)> GetHistory(ReferenceTables tables)
    {
        foreach (var row in tables["gift-cards"])
        {
            yield return (At(row, "issuedOn", 9), services => IssueGiftCardAsync(services, row));
        }

        foreach (var row in tables["purchase-orders"])
        {
            yield return (row["orderedOn"] is null ? new DateTime(2026, 12, 4, 15, 0, 0, DateTimeKind.Unspecified) : At(row, "orderedOn", 9), services => CreatePurchaseOrderAsync(services, tables, row));

            if (row["receivedOn"] is not null)
            {
                // Early in the morning, or later in the day it was ordered.
                yield return (At(row, "receivedOn", row["receivedOn"] == row["orderedOn"] ? 16 : 7), services => ReceivePurchaseOrderAsync(services, tables, row));
            }
        }

        foreach (var row in tables["orders"])
        {
            yield return (row.Time("placedAt").Value, services => PlaceOrderAsync(services, tables, row));

            if (row["status"] is "Canceled" or "CanceledByStore")
            {
                yield return (row.Time("placedAt").Value.AddHours(2), services => CancelOrderAsync(services, row));
            }
        }

        foreach (var row in tables["order-refunds"])
        {
            yield return (row.Time("refundedAt").Value, services => RefundOrderAsync(services, row));
        }

        // The staff give back what the buyer paid, which the store does not suggest for an order with a coupon.
        var refunds = new ReferenceAnswers(tables).Sales.ReturnValues;

        foreach (var row in tables["order-returns"])
        {
            yield return (row.Time("requestedAt").Value, services => RequestReturnAsync(services, tables, row));

            if (row["closedAt"] is not null)
            {
                yield return (row.Time("closedAt").Value, services => HandleReturnAsync(services, tables, row, refunds[row.Key]));
            }
        }

        static DateTime At(ReferenceRow row, string column, int hour)
            => row.Date(column).Value.ToDateTime(new TimeOnly(hour, 0));
    }

    private static Task<GiftCard> IssueGiftCardAsync(IServiceProvider services, ReferenceRow row)
        => services.GetRequiredService<GiftCardService>().IssueAsync(row.Number("value"), row["currency"], "Issued", card =>
        {
            card.ItemId = ReferenceId.For("gift-card", row.Key);
            card.IsEnabled = row.Flag("enabled");
            card.RecipientName = row["recipientName"];
            card.RecipientEmail = row["recipientEmail"];
            card.Note = row["note"];

            // The card works through the day it expires on.
            card.ExpiresUtc = row.Date("expiresOn") is { } expires ? ReferenceSeedContext.ToUtc(expires.AddDays(1).ToDateTime(TimeOnly.MinValue)) : null;
        }, row["code"], Actor);

    private static async Task CreatePurchaseOrderAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var supplier = tables.Find("suppliers", row["supplier"]);
        var items = services.GetRequiredService<IStockItemStore>();
        var now = ReferenceSeedContext.ToUtc((row.Date("orderedOn") ?? new DateOnly(2026, 12, 4)).ToDateTime(new TimeOnly(9, 0)));
        var order = new PurchaseOrder
        {
            ItemId = ReferenceId.For("purchase-order", row.Key),
            Number = row["number"],
            Supplier = supplier["name"],
            SupplierEmail = supplier["email"],
            Currency = supplier["currency"],
            LocationId = GetLocationId(row["location"]),
            Note = row["note"],
            Status = row["status"] switch
            {
                "Draft" => PurchaseOrderStatus.Draft,
                "Canceled" => PurchaseOrderStatus.Canceled,
                _ => PurchaseOrderStatus.Ordered,
            },

            // Noon UTC reads as the same date in every time zone, as the store writes it.
            ExpectedUtc = row.Date("expectedOn")?.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc),
            OrderedUtc = row["orderedOn"] is null ? null : now,
            CreatedUtc = now,
            ModifiedUtc = now,
        };

        foreach (var line in tables["purchase-order-lines"].Where(line => line["purchaseOrder"] == row.Key))
        {
            var product = tables.Find("products", line["product"]);
            var item = await items.FindAsync(ReferenceId.For("product", product.Key), variantId: null);

            order.Lines.Add(new PurchaseOrderLine
            {
                LineId = ReferenceId.For("purchase-order-line", line.Key),
                StockItemId = item.ItemId,
                Title = product["title"],
                Sku = product["sku"],
                Ordered = line.Integer("ordered"),
                UnitCost = line.Number("unitCost"),
            });
        }

        await services.GetRequiredService<IPurchaseOrderStore>().CreateAsync(order);
    }

    private static async Task ReceivePurchaseOrderAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var order = await services.GetRequiredService<IPurchaseOrderStore>().FindByIdAsync(ReferenceId.For("purchase-order", row.Key));

        var quantities = tables["purchase-order-lines"].Where(line => line["purchaseOrder"] == row.Key).ToDictionary(line => ReferenceId.For("purchase-order-line", line.Key), line => line.Integer("received"));
        var received = await services.GetRequiredService<PurchaseOrderReceiver>().ReceiveAsync(order, quantities, new StockActor(null, "Derek Sullivan"));

        Check(row, received == quantities.Values.Sum() ? null : $"{received} units were received.");
    }

    private static async Task PlaceOrderAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var clock = services.GetRequiredService<global::OrchardCore.Modules.IClock>();
        var pricing = await services.GetRequiredService<ICartService>().PriceAsync(new Cart
        {
            ItemId = ReferenceId.For("cart", row.Key),
            Currency = row["currency"],
            KeepsCurrency = true,
            CreatedUtc = clock.UtcNow,
            ModifiedUtc = clock.UtcNow,
            Lines = [.. tables["order-lines"].Where(line => line["order"] == row.Key).Select(line => new CartLine
            {
                LineId = ReferenceId.For("order-line", line.Key),
                ContentItemId = ReferenceId.For("product", line["product"]),
                Quantity = line.Integer("quantity"),
                AddedUtc = clock.UtcNow,
            })],
        });

        var created = pricing.CanCheckout
            ? await services.GetRequiredService<IOrderService>().CreateFromCartAsync(pricing, order => ConfigureOrder(order, tables, row))
            : throw Failed(row, string.Join(" ", pricing.Lines.Select(line => line.Problem?.Value)));

        if (!created.Succeeded)
        {
            throw Failed(row, string.Join(" ", created.Problems));
        }

        // The checkout finds its order in the store.
        await services.GetRequiredService<ISession>().SaveChangesAsync();

        var engine = services.GetRequiredService<ICheckoutEngine>();
        var session = await engine.StartAsync(new StartCheckoutRequest
        {
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = created.Order.ItemId,
        });
        var flow = new CheckoutFlow(session);

        if (services.GetService<ICheckoutContactStep>() is { } contact)
        {
            var saved = await contact.SaveAsync(flow, new CheckoutContactDetails
            {
                Name = created.Order.CustomerName,
                Email = created.Order.CustomerEmail,
                Phone = created.Order.CustomerPhone,
                BillingAddress = created.Order.BillingAddress,
            });

            Check(row, saved.Saved ? null : string.Join(" ", saved.Errors.Select(error => error.Message)));
        }

        if (row["coupon"] is { } coupon)
        {
            Check(row, await services.GetRequiredService<CheckoutCouponService>().ApplyAsync(flow, tables.Find("coupons", coupon)["code"], clientAddress: null));
        }

        if (row["giftCard"] is { } giftCard)
        {
            Check(row, await services.GetRequiredService<GiftCardCheckoutService>().ApplyAsync(flow, tables.Find("gift-cards", giftCard)["code"], clientAddress: null));
        }

        var sessions = services.GetRequiredService<ICheckoutSessionStore>();

        await sessions.SaveAsync(session);

        switch (row["status"])
        {
            case "Draft":
            case "Canceled":
                return;

            case "Paid":
            case "CanceledByStore":
                break;

            default:
                throw Failed(row, $"The status '{row["status"]}' of an order is unknown.");
        }

        var begun = await engine.BeginPaymentAsync(session.SessionId, new BeginPaymentOptions { ProviderKey = TestCheckoutPaymentProvider.ProviderKey });

        if (!begun.Succeeded)
        {
            throw Failed(row, begun.ErrorMessage);
        }

        var completed = await engine.TryCompleteAsync(session.SessionId);

        if (!completed.IsCompleted)
        {
            throw Failed(row, $"{completed.Status} {completed.BlockingStepKey} {completed.ErrorMessage}");
        }
    }

    private static void ConfigureOrder(Order order, ReferenceTables tables, ReferenceRow row)
    {
        order.ItemId = ReferenceId.For("order", row.Key);
        order.OrderNumber = row["number"];

        var customer = tables.Find("customers", row["customer"]);

        order.CustomerId = ReferenceId.For("customer", customer.Key);
        order.CustomerName = customer["companyName"] ?? $"{customer["firstName"]} {customer["lastName"]}";
        order.CustomerEmail = customer["email"];
        order.CustomerPhone = customer["phone"];
        order.BillingAddress = order.ShippingAddress = CoreLayer.ReadAddress(customer, customer["companyName"] is null ? order.CustomerName : null, customer["companyName"]);
    }

    private static async Task CancelOrderAsync(IServiceProvider services, ReferenceRow row)
    {
        var order = await FindOrderAsync(services, row.Key);

        if (row["status"] == "Canceled")
        {
            // The buyer left the checkout.
            var sessions = services.GetRequiredService<ICheckoutSessionStore>();
            var sessionId = (await FindSessionAsync()).SessionId;

            await services.GetRequiredService<ICheckoutEngine>().CancelAsync(sessionId, "The buyer canceled.");

            var canceled = await FindSessionAsync();

            Check(row, canceled.Status == CheckoutSessionStatus.Canceled ? null : $"The checkout is {canceled.Status}.");

            return;

            async Task<CheckoutSession> FindSessionAsync()
                => (await sessions.ListByReferenceAsync(CheckoutReferenceTypes.Order, order.ItemId, 0, 1)).Single();
        }

        var result = await services.GetRequiredService<IOrderOperationsService>().CancelAsync(order, row["note"], refund: true, restock: true, Actor);

        Check(row, result.Succeeded ? null : string.Join(" ", result.Errors));
    }

    private static async Task RefundOrderAsync(IServiceProvider services, ReferenceRow row)
    {
        var order = await FindOrderAsync(services, row["order"]);
        var amount = row["amount"] == "all" ? (decimal?)null : row.Number("amount");
        var result = await services.GetRequiredService<IOrderOperationsService>().RefundAsync(order, amount, row["reason"], row.Flag("restock"), Actor);

        Check(row, result.Succeeded ? null : string.Join(" ", result.Errors));
    }

    private static async Task RequestReturnAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var order = await FindOrderAsync(services, row["order"]);
        var (_, problems) = await services.GetRequiredService<OrderReturnService>().RequestAsync(order, new OrderReturnRequest
        {
            Lines = [.. tables["order-return-lines"].Where(line => line["return"] == row.Key).Select(line => (ReferenceId.For("order-line", line["orderLine"]), line.Integer("quantity"), line["reason"]))],
            Resolution = row["resolution"] == "Exchange" ? OrderReturnResolution.Exchange : OrderReturnResolution.Refund,
            ExchangeFor = row["resolution"] == "Exchange" ? row["comment"] : null,
            Comment = row["comment"],
        });

        Check(row, problems.Count == 0 ? null : string.Join(" ", problems));
    }

    private static async Task HandleReturnAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row, decimal refund)
    {
        var returns = services.GetRequiredService<OrderReturnService>();
        var orderReturn = (await services.GetRequiredService<IOrderReturnStore>().ListByOrderAsync(ReferenceId.For("order", row["order"])))
            .Single(entry => entry.CreatedUtc == ReferenceSeedContext.ToUtc(row.Time("requestedAt").Value));
        var lines = tables["order-return-lines"].Where(line => line["return"] == row.Key).ToList();

        switch (row["status"])
        {
            case "Canceled":
                Check(row, Describe(await returns.WithdrawAsync(orderReturn)));
                break;

            case "Rejected":
                Check(row, Describe(await returns.RejectAsync(orderReturn, row["message"], Actor)));
                break;

            case "Approved":
                Check(row, Describe(await returns.ApproveAsync(orderReturn, row["message"], Actor)));
                break;

            case "Received":
            case "Completed":
                Check(row, Describe(await returns.ApproveAsync(orderReturn, row["message"], Actor)));
                Check(row, Describe(await returns.ReceiveAsync(orderReturn, [.. lines.Where(line => line.Flag("restocked")).Select(line => ReferenceId.For("order-line", line["orderLine"]))], GetLocationId("main"), actorId: null, Actor)));

                if (row["status"] == "Completed")
                {
                    Check(row, row["resolution"] == "Exchange"
                        ? Describe(await returns.CompleteExchangeAsync(orderReturn, row["message"], Actor))
                        : string.Join(" ", await returns.RefundAsync(orderReturn, refund, Actor)));
                }

                break;

            default:
                throw Failed(row, $"The status '{row["status"]}' of a return that is closed is unknown.");
        }

        static string Describe(bool done)
            => done ? null : "The return was not in a state that allows it.";
    }

    private static async Task<Order> FindOrderAsync(IServiceProvider services, string key)
        => await services.GetRequiredService<IOrderStore>().FindByIdAsync(ReferenceId.For("order", key))
            ?? throw new InvalidOperationException($"The order '{key}' was not placed.");

    private static void Check(ReferenceRow row, string error)
    {
        if (!string.IsNullOrEmpty(error))
        {
            throw Failed(row, error);
        }
    }

    private static InvalidOperationException Failed(ReferenceRow row, string error)
        => new($"The row '{row.Key}' could not be written: {error}");
}
