using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// The prices suppliers charge, from their price lists (plan M16 (6)). Registered by the Purchase Orders feature when
/// the Accounts feature is on, as the supplier directory is; without it nothing is priced and costs are entered by hand.
/// A price applies only on the day it is valid, to a purchase order or requisition in the list's currency, and only
/// while the account is a published supplier.
/// </summary>
public interface ISupplierPriceService
{
    /// <summary>
    /// Gets what a supplier charges for a stock item's product or variant.
    /// </summary>
    /// <param name="supplierAccountId">The supplier's account.</param>
    /// <param name="item">The stock item bought.</param>
    /// <param name="quantity">How many units are bought.</param>
    /// <param name="currency">The currency of the purchase order or requisition.</param>
    /// <param name="day">The day the price must be valid on, or <see langword="null"/> for today in the site's time
    /// zone.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The supplier with the price, whose price is <see langword="null"/> when none applies; or
    /// <see langword="null"/> when the account is not a published supplier.</returns>
    Task<SupplierQuote> QuoteAsync(string supplierAccountId, StockItem item, int quantity, string currency, DateOnly? day = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the supplier with the lowest valid price for a stock item's product or variant: on a tie, the one that
    /// delivers soonest, then by name.
    /// </summary>
    /// <param name="item">The stock item bought.</param>
    /// <param name="quantity">How many units are bought.</param>
    /// <param name="currency">The currency of the purchase order or requisition.</param>
    /// <param name="day">The day the price must be valid on, or <see langword="null"/> for today in the site's time
    /// zone.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The cheapest supplier with its price, or <see langword="null"/> when no supplier prices it.</returns>
    Task<SupplierQuote> FindCheapestAsync(StockItem item, int quantity, string currency, DateOnly? day = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives the lines of a draft purchase order from a supplier account the supplier's prices, for each line's stock
    /// item and the order's currency. Without <paramref name="before"/>, every line takes its price (a purchase order
    /// made from requisitions). With it, a line that is new and has no cost yet takes its price, and a line whose
    /// quantity changed while its cost stayed the price for its old quantity takes the price for its new one; a cost the
    /// buyer typed is kept. A line no price applies to keeps its cost.
    /// </summary>
    /// <param name="order">The purchase order.</param>
    /// <param name="before">The quantity and cost of each line before the change, from
    /// <see cref="SupplierPricing.Snapshot"/>, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many lines took a price, and the longest lead time of the lines looked at (the price's, else the
    /// supplier's).</returns>
    Task<SupplierPricingResult> PriceOrderAsync(PurchaseOrder order, IReadOnlyDictionary<string, (int Ordered, decimal UnitCost)> before = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives a requisition line being added its supplier's price for its quantity and the requisition's currency. A line
    /// without a supplier first takes the supplier with the lowest valid price, if any.
    /// </summary>
    /// <param name="requisition">The requisition.</param>
    /// <param name="line">The line.</param>
    /// <param name="item">The stock item the line asks for.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The supplier with the price, or <see langword="null"/>.</returns>
    Task<SupplierQuote> PriceRequisitionLineAsync(PurchaseRequisition requisition, PurchaseRequisitionLine line, StockItem item, CancellationToken cancellationToken = default);
}

/// <summary>
/// What a supplier charges for a product or variant.
/// </summary>
/// <param name="Supplier">The supplier.</param>
/// <param name="Price">The price that applies, or <see langword="null"/> when none does.</param>
/// <param name="Currency">The currency of the price list, or <see langword="null"/> when the supplier has none.</param>
public sealed record SupplierQuote(SupplierInfo Supplier, SupplierPrice Price, string Currency)
{
    /// <summary>
    /// Gets the cost of one unit, or <see langword="null"/> when no price applies.
    /// </summary>
    public decimal? UnitCost
        => Price?.UnitCost;

    /// <summary>
    /// Gets how many days the supplier takes to deliver: the price's lead time when it has one, else the supplier's.
    /// </summary>
    public int? LeadTimeDays
        => Price?.LeadTimeDays ?? Supplier?.LeadTimeDays;
}

/// <summary>
/// What pricing a purchase order's lines did.
/// </summary>
/// <param name="Priced">How many lines took a price.</param>
/// <param name="LeadTimeDays">The longest lead time of the lines looked at, or <see langword="null"/>.</param>
public sealed record SupplierPricingResult(int Priced, int? LeadTimeDays)
{
    /// <summary>
    /// Nothing was priced.
    /// </summary>
    public static readonly SupplierPricingResult None = new(0, null);
}
