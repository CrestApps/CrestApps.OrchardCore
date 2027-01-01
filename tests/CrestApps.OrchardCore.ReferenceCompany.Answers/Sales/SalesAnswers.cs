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

    private Dictionary<string, OrderAnswer> ReadOrders()
    {
        var prices = _tables["products"].ToDictionary(row => row.Key, row => row.Number("price"), StringComparer.Ordinal);
        var lines = _tables["order-lines"].ToLookup(row => row["order"], StringComparer.Ordinal);
        var refunds = _tables["order-refunds"].ToLookup(row => row["order"], StringComparer.Ordinal);
        var returns = _tables["order-returns"].Where(row => row["refund"] == "line").ToLookup(row => row["order"], StringComparer.Ordinal);
        var returnLines = _tables["order-return-lines"].ToLookup(row => row["return"], StringComparer.Ordinal);
        var orderLines = _tables["order-lines"].ToDictionary(row => row.Key, StringComparer.Ordinal);
        var orders = new Dictionary<string, OrderAnswer>(StringComparer.Ordinal);

        foreach (var row in _tables["orders"])
        {
            var subtotal = lines[row.Key].Sum(line => prices[line["product"]] * line.Integer("quantity"));
            var discount = GetDiscount(row["coupon"], subtotal);
            var total = subtotal - discount;
            var paid = row["status"] is "Paid" or "CanceledByStore";
            var byGiftCard = 0m;

            if (paid && row["giftCard"] is { } card)
            {
                byGiftCard = Math.Min(total, _giftCards[card]);
                _giftCards[card] -= byGiftCard;
            }

            var refunded = row["status"] == "CanceledByStore" ? total : 0m;

            foreach (var refund in refunds[row.Key])
            {
                refunded += refund["amount"] == "all" ? total - refunded : refund.Number("amount");
            }

            refunded += returns[row.Key]
                .SelectMany(entry => returnLines[entry.Key])
                .Sum(line => prices[orderLines[line["orderLine"]]["product"]] * line.Integer("quantity"));

            orders[row.Key] = new OrderAnswer(row.Key, row["number"], row["currency"], subtotal, discount, total, paid, byGiftCard, refunded);
        }

        return orders;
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
        var restockedOrders = _tables["order-refunds"].Where(row => row["amount"] == "all" && row.Flag("restock")).Select(row => row["order"]).ToHashSet(StringComparer.Ordinal);
        var returned = _tables["order-return-lines"].Where(row => row.Flag("restocked")).ToDictionary(row => row["orderLine"], row => row.Integer("quantity"), StringComparer.Ordinal);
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
                    case "Paid" when !restockedOrders.Contains(order.Key):
                        onHand -= line.Integer("quantity") - returned.GetValueOrDefault(line.Key);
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

        var pack = product.Integer("supplierPack");
        var quantity = Math.Max(RoundUp(missing), RoundUp(product.Integer("supplierMinimum")));

        return new ReorderAnswer(stock.Product, product["supplier"], quantity, product.Number("cost"), _tables.Find("suppliers", product["supplier"])["currency"]);

        int RoundUp(int units)
            => (units + pack - 1) / pack * pack;
    }
}
