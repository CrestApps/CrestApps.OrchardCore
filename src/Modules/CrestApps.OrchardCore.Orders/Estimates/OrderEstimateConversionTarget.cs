using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders.Estimates;

/// <summary>
/// With Invoicing Estimates on, the section of an accepted estimate that sells products can be turned into an order
/// (plan M10 F).
/// </summary>
[RequireFeatures(InvoicingConstants.Features.Estimates)]
public sealed class EstimatesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddEstimateConversionTarget<OrderEstimateConversionTarget>();
}

/// <summary>
/// Turns the product section of an accepted estimate into an order for the estimate's customer (plan M10): a draft
/// order the store made, as from the draft order page, with one line per product line at the price the customer
/// accepted (less the line's and the estimate's discounts), in the estimate's currency, for its account, sent to its
/// contact. Making it runs the order's own events, so stock is held, webhooks are sent and workflows start as for any
/// order. Invoicing runs it once per estimate and section. It refuses a section with recurring lines (they become an
/// agreement), lines that sell no product, quantities that aren't whole units, and an estimate made from an order's
/// quote, which is that order already.
/// </summary>
internal sealed class OrderEstimateConversionTarget : IEstimateConversionTarget
{
    private static readonly System.ComponentModel.DataAnnotations.EmailAddressAttribute _emailAddress = new();

    private readonly DraftOrderService _drafts;
    private readonly IOrderService _orders;
    private readonly IOrderStore _store;
    private readonly IHttpContextAccessor _httpContextAccessor;

    // Why the last conversion made nothing, such as a product that is out of stock.
    private string _problem;

    internal readonly IStringLocalizer S;

    public OrderEstimateConversionTarget(
        DraftOrderService drafts,
        IOrderService orders,
        IOrderStore store,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<OrderEstimateConversionTarget> stringLocalizer)
    {
        _drafts = drafts;
        _orders = orders;
        _store = store;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public string Name => OrderConstants.RecordKind;

    public bool CanConvert(Estimate estimate, EstimateSection section)
        => Refusal(estimate, section) is null;

    public string ExplainRefusal(Estimate estimate, EstimateSection section)
        => Refusal(estimate, section) ?? _problem;

    public async Task<string> ConvertAsync(Estimate estimate, EstimateSection section, CancellationToken cancellationToken = default)
    {
        _problem = Refusal(estimate, section);

        if (_problem is not null)
        {
            return null;
        }

        var lines = AmountLines(section);
        var user = _httpContextAccessor.HttpContext?.User;
        var actor = user?.Identity?.IsAuthenticated == true ? user.Identity.Name : null;
        var input = new DraftOrderInput
        {
            CustomerEmail = estimate.BillTo.Contact.Email.Trim(),
            CustomerName = estimate.BillTo.Contact.Name,
            Currency = estimate.Currency,
            Note = string.IsNullOrWhiteSpace(section.Title)
                ? S["Estimate {0}, as accepted.", estimate.Number].Value
                : S["Estimate {0}, {1}, as accepted.", estimate.Number, section.Title].Value,
            Lines = [.. lines.Select(line => new DraftOrderLineInput(line.Id, line.ProductId.Trim(), VariantId: null, (int)line.Quantity, AcceptedUnitPrice(estimate, line)))],
        };

        // Priced first, so a product the store sells in another currency is refused before any order is made.
        var pricing = await _drafts.PriceAsync(input, cartId: null, estimate.Currency, cancellationToken);

        if (!string.IsNullOrEmpty(estimate.Currency) && !string.IsNullOrEmpty(pricing.Currency) && !string.Equals(pricing.Currency, estimate.Currency, StringComparison.OrdinalIgnoreCase))
        {
            _problem = S["The store sells these products in {0}, and the estimate is in {1}. Make the order on the draft order page.", pricing.Currency, estimate.Currency].Value;

            return null;
        }

        var (order, problems) = await _drafts.SaveAsync(existing: null, input, actor, cancellationToken);

        if (order is null)
        {
            _problem = S["The order couldn't be made: {0}", string.Join(" ", problems)].Value;

            return null;
        }

        var accepted = lines.ToDictionary(line => line.Id, StringComparer.Ordinal);

        foreach (var orderLine in order.Lines)
        {
            if (accepted.TryGetValue(orderLine.LineId ?? string.Empty, out var line))
            {
                // Tax follows the estimate: a line it didn't tax is sold without tax, and a line's own tax category
                // stays the one the estimate taxed it by.
                if ((line.TaxTreatment ?? estimate.BillTo.TaxTreatment) != TaxTreatment.Taxable)
                {
                    orderLine.ExcludeFromTax = true;
                }

                if (!string.IsNullOrWhiteSpace(line.TaxCategoryCode))
                {
                    orderLine.TaxCategoryCode = line.TaxCategoryCode;
                }
            }
        }

        order.AccountId = estimate.BillTo.Party is { Kind: PartyKinds.Account, IsEmpty: false } party ? party.Id : order.AccountId;
        order.Source = new RecordRef(InvoicingConstants.EstimateReferenceType, estimate.ItemId);
        order.PurchaseOrderNumber ??= estimate.PurchaseOrderNumber;
        order.ShippingAddress ??= estimate.BillTo.ShippingAddress;

        // Saved with the order, in the conversion's unit of work.
        await _store.UpdateAsync(order, cancellationToken);
        await _orders.AddNoteAsync(order, string.IsNullOrWhiteSpace(section.Title)
            ? S["Made from accepted estimate {0}.", estimate.Number]
            : S["Made from section {1} of accepted estimate {0}.", estimate.Number, section.Title], OrderNoteKind.Event, actor, cancellationToken);

        return $"{OrderConstants.RecordKind}:{order.ItemId}";
    }

    /// <summary>
    /// The price of one unit of a line as the customer accepted it: its net amount less its share of the estimate's
    /// discounts (with tax, when the estimate's prices include it), over its quantity.
    /// </summary>
    internal static decimal AcceptedUnitPrice(Estimate estimate, DocumentLine line)
    {
        if (line.Quantity == 0m)
        {
            return line.UnitPrice;
        }

        return Math.Round(AcceptedAmount(estimate, line) / line.Quantity, 6, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// What a line comes to as the customer accepted it, worked out by the estimate's calculator, or from its price and
    /// own discount when the estimate was never calculated.
    /// </summary>
    internal static decimal AcceptedAmount(Estimate estimate, DocumentLine line)
    {
        var gross = line.Quantity * line.UnitPrice;

        if (line.Net == 0m && gross != 0m)
        {
            return gross - (line.DiscountAmount ?? (line.DiscountPercent is { } percent ? gross * percent / 100m : 0m));
        }

        return estimate.PricesIncludeTax ? line.Total : line.Net - line.DocumentDiscount;
    }

    // The lines of the section that carry an amount: what the order is made of.
    internal static List<DocumentLine> AmountLines(EstimateSection section)
        => [.. section.IncludedLines.Where(line => line.HasAmount)];

    private string Refusal(Estimate estimate, EstimateSection section)
    {
        if (estimate is null || section is null)
        {
            return S["Only a section of an estimate becomes an order."].Value;
        }

        if (string.Equals(estimate.SourceType, InvoicingConstants.OrderReferenceType, StringComparison.Ordinal))
        {
            return S["This estimate was sent for an order's quote, so it is that order already."].Value;
        }

        var lines = AmountLines(section);

        if (lines.Count == 0)
        {
            return S["The section has nothing to order."].Value;
        }

        if (lines.Any(EstimateSections.IsRecurring))
        {
            return S["The section has recurring lines, which become an agreement. Put the products in a section of their own to order them."].Value;
        }

        if (lines.Where(line => string.IsNullOrWhiteSpace(line.ProductId)).Select(line => line.Name).ToList() is { Count: > 0 } free)
        {
            return S["An order holds products only, and these lines sell none: {0}.", string.Join(", ", free)].Value;
        }

        if (lines.Where(line => line.Quantity <= 0m || line.Quantity != decimal.Truncate(line.Quantity) || AcceptedAmount(estimate, line) < 0m).Select(line => line.Name).ToList() is { Count: > 0 } uneven)
        {
            return S["An order sells whole units at a price of zero or more. Check these lines: {0}.", string.Join(", ", uneven)].Value;
        }

        if (estimate.BillTo?.Contact?.Email is not { } email || string.IsNullOrWhiteSpace(email) || !_emailAddress.IsValid(email.Trim()))
        {
            return S["The estimate has no e-mail address for its customer, and an order is sent to one."].Value;
        }

        return null;
    }
}
