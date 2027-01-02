namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The answers about products, stock, orders, returns and gift cards.
/// </summary>
public sealed class SalesAnswers
{
    /// <summary>
    /// How full a product is ordered up to: this many times its threshold.
    /// </summary>
    public const int ReorderFactor = 3;

    private static readonly TimeSpan _holdTime = TimeSpan.FromHours(1);

    private readonly ReferenceTables _tables;
    private readonly DateTime _moment;
    private readonly Dictionary<string, decimal> _giftCards;
    private readonly Dictionary<string, decimal> _returnValues = new(StringComparer.Ordinal);
    private readonly HashSet<string> _restockedOrders = new(StringComparer.Ordinal);

    internal SalesAnswers(ReferenceTables tables, DateTime moment)
    {
        _tables = tables;
        _moment = moment;
        _giftCards = tables["gift-cards"].ToDictionary(row => row.Key, row => row.Number("value"), StringComparer.Ordinal);

        Orders = ReadOrders();
        Stock = ReadStock();
        Reorder = [.. Stock.Values.Where(stock => stock.IsLow).Select(GetReorder).OfType<ReorderAnswer>()];
    }

    /// <summary>
    /// Gets every order by its key.
    /// </summary>
    public IReadOnlyDictionary<string, OrderAnswer> Orders { get; }

    /// <summary>
    /// Gets the stock of every product that is counted, by its key.
    /// </summary>
    public IReadOnlyDictionary<string, StockAnswer> Stock { get; }

    /// <summary>
    /// Gets what to order: the low products that are still made, less what is on its way, up to <see cref="ReorderFactor"/>
    /// times the threshold, in full packs and at least the supplier's minimum.
    /// </summary>
    public IReadOnlyList<ReorderAnswer> Reorder { get; }

    /// <summary>
    /// Gets what is left on every gift card, by its key.
    /// </summary>
    public IReadOnlyDictionary<string, decimal> GiftCardBalances => _giftCards;

    /// <summary>
    /// Gets what the buyer paid for the units of each return, by the return's key: what a refund of it gives back. A coupon
    /// of the order makes it less than the price of the units, and a refund never gives back more than is left to refund.
    /// </summary>
    public IReadOnlyDictionary<string, decimal> ReturnValues => _returnValues;

    private Dictionary<string, OrderAnswer> ReadOrders()
    {
        var prices = _tables["products"].ToDictionary(row => row.Key, row => row.Number("price"), StringComparer.Ordinal);
        var lines = _tables["order-lines"].ToLookup(row => row["order"], StringComparer.Ordinal);
        var orders = new Dictionary<string, OrderAnswer>(StringComparer.Ordinal);

        foreach (var row in _tables["orders"])
        {
            var subtotal = lines[row.Key].Sum(line => prices[line["product"]] * line.Integer("quantity"));
            var discount = GetDiscount(row["coupon"], subtotal);

            orders[row.Key] = new OrderAnswer(row.Key, row["number"], row["currency"], subtotal, discount, subtotal - discount, row["status"] is "Paid" or "CanceledByStore", 0m, 0m);
        }

        // What moved money, in the order it happened: a gift card that got money back can pay a later order with it. A stable
        // sort, so what happened at the same minute stays in the order of the tables.
        var events = new List<(DateTime Time, Action Apply)>();

        foreach (var row in _tables["orders"].Where(row => orders[row.Key].IsPaid))
        {
            events.Add((row.Time("placedAt").Value, () => PayByGiftCard(row)));

            if (row["status"] == "CanceledByStore")
            {
                events.Add((row.Time("placedAt").Value.AddHours(2), () => Refund(row.Key, orders[row.Key].Refundable)));
            }
        }

        foreach (var row in _tables["order-refunds"])
        {
            events.Add((row.Time("refundedAt").Value, () =>
            {
                Refund(row["order"], row["amount"] == "all" ? orders[row["order"]].Refundable : row.Number("amount"));

                // What was sold goes back on the shelf once everything is refunded.
                if (row.Flag("restock") && orders[row["order"]].Refundable == 0m)
                {
                    _restockedOrders.Add(row["order"]);
                }
            }));
        }

        // A return is refunded when it is completed; one that is exchanged moves goods, not money.
        foreach (var row in _tables["order-returns"].Where(row => row["status"] == "Completed" && row["resolution"] == "Refund"))
        {
            events.Add((row.Time("closedAt").Value, () =>
            {
                _returnValues[row.Key] = GetReturnValue(row, orders[row["order"]], prices);
                Refund(row["order"], _returnValues[row.Key]);
            }));
        }

        foreach (var (_, apply) in events.OrderBy(entry => entry.Time))
        {
            apply();
        }

        foreach (var row in _tables["order-returns"].Where(row => !_returnValues.ContainsKey(row.Key)))
        {
            _returnValues[row.Key] = GetReturnValue(row, orders[row["order"]], prices);
        }

        return orders;

        void PayByGiftCard(ReferenceRow row)
        {
            if (row["giftCard"] is { } card)
            {
                var order = orders[row.Key];
                var amount = Math.Min(order.Total, _giftCards[card]);

                _giftCards[card] -= amount;
                orders[row.Key] = order with { PaidByGiftCard = amount };
            }
        }

        // The card payment is refunded first. What is left of the refund goes back on the gift card.
        void Refund(string key, decimal amount)
        {
            var order = orders[key];
            var byCard = order.Total - order.PaidByGiftCard;
            var toGiftCard = Math.Max(0m, order.Refunded + amount - byCard) - Math.Max(0m, order.Refunded - byCard);

            if (toGiftCard > 0m)
            {
                _giftCards[_tables.Find("orders", key)["giftCard"]] += toGiftCard;
            }

            orders[key] = order with { Refunded = order.Refunded + amount };
        }
    }

    // What the buyer paid for the returned units: their price less their part of the order's discount.
    private decimal GetReturnValue(ReferenceRow orderReturn, OrderAnswer order, Dictionary<string, decimal> prices)
    {
        var listed = _tables["order-return-lines"]
            .Where(line => line["return"] == orderReturn.Key)
            .Sum(line => prices[_tables.Find("order-lines", line["orderLine"])["product"]] * line.Integer("quantity"));

        var paid = Math.Min(order.Total, Math.Round(listed * order.Total / order.Subtotal, 2, MidpointRounding.AwayFromZero));

        // What is refunded, or still can be, is never more than what is left of the payment: other refunds of the order count,
        // and so does the cent that rounding each return can add. An exchange or a return that was turned down gives no money
        // back, so it stays what the units cost.
        return orderReturn["resolution"] == "Refund" && orderReturn["status"] is not ("Rejected" or "Canceled")
            ? Math.Min(order.Refundable, paid)
            : paid;
    }

    private decimal GetDiscount(string couponKey, decimal subtotal)
    {
        if (couponKey is null)
        {
            return 0m;
        }

        var coupon = _tables.Find("coupons", couponKey);

        return coupon["kind"] == "Percentage"
            ? Math.Round(subtotal * coupon.Number("percentage") / 100m, 2, MidpointRounding.AwayFromZero)
            : Math.Min(subtotal, coupon.Number("amount"));
    }

    private Dictionary<string, StockAnswer> ReadStock()
    {
        var lines = _tables["order-lines"].ToLookup(row => row["product"], StringComparer.Ordinal);
        var orders = _tables["orders"].ToDictionary(row => row.Key, StringComparer.Ordinal);
        var returned = _tables["order-return-lines"].Where(row => row.Flag("restocked") && _tables.Find("order-returns", row["return"])["status"] is ("Received" or "Completed")).ToLookup(row => row["orderLine"], row => row.Integer("quantity"), StringComparer.Ordinal);
        var purchaseLines = _tables["purchase-order-lines"].ToLookup(row => row["product"], StringComparer.Ordinal);
        var stock = new Dictionary<string, StockAnswer>(StringComparer.Ordinal);

        foreach (var product in _tables["products"].Where(row => row["type"] == "Good"))
        {
            var onHand = product.Integer("openingMain") + product.Integer("openingShowroom");
            var held = 0;

            foreach (var line in lines[product.Key])
            {
                var order = orders[line["order"]];

                switch (order["status"])
                {
                    case "Paid" when !_restockedOrders.Contains(order.Key):
                        onHand -= line.Integer("quantity") - returned[line.Key].Sum();
                        break;

                    // A checkout that was not finished holds its goods for an hour.
                    case "Draft" when order.Time("placedAt") + _holdTime > _moment:
                        held += line.Integer("quantity");
                        break;
                }
            }

            onHand += purchaseLines[product.Key].Sum(line => line.Integer("received"));

            // A draft was not sent, and a canceled one brings nothing.
            var onOrder = purchaseLines[product.Key]
                .Where(line => _tables.Find("purchase-orders", line["purchaseOrder"])["status"] is "Ordered" or "PartiallyReceived")
                .Sum(line => line.Integer("ordered") - line.Integer("received"));

            stock[product.Key] = new StockAnswer(product.Key, onHand, held, product.Integer("lowStockThreshold"), onOrder);
        }

        return stock;
    }

    private ReorderAnswer GetReorder(StockAnswer stock)
    {
        var product = _tables.Find("products", stock.Product);
        var missing = (stock.Threshold * ReorderFactor) - stock.Available - stock.OnOrder;

        if (product.Flag("discontinued") || missing <= 0)
        {
            return null;
        }

        // A supplier without a pack size or a minimum sells single units.
        var pack = (int)(product.NumberOrNull("supplierPack") ?? 1m);
        var quantity = Math.Max(RoundUp(missing), RoundUp((int)(product.NumberOrNull("supplierMinimum") ?? 0m)));

        return new ReorderAnswer(stock.Product, product["supplier"], quantity, product.Number("cost"), _tables.Find("suppliers", product["supplier"])["currency"]);

        int RoundUp(int units)
            => (units + pack - 1) / pack * pack;
    }
}
