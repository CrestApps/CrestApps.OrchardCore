using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Fingerprints the offer an approver approves, so a change to it after the approval asks for a new one. What a customer
/// accepts is kept by the evidence of the acceptance instead (<see cref="EstimateAcceptanceText"/>).
/// </summary>
public static class EstimateOfferHash
{
    /// <summary>
    /// Returns the fingerprint of the offer an approver approves: its currency, customer, lines with what they sell, their
    /// prices, discounts, costs, terms and choices, and its charges. An approval holds for that offer only, so another
    /// product at the same price needs a new one.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>The SHA-256 of the offer, as lowercase hexadecimal.</returns>
    public static string Compute(Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        var content = new
        {
            estimate.Currency,
            estimate.PricesIncludeTax,
            Party = estimate.BillTo?.Party.ToString(),
            Lines = (estimate.Lines ?? []).Select(line => new
            {
                line.Id,
                Kind = line.Kind.ToString(),
                line.ProductId,
                line.Sku,
                line.Name,
                line.Description,
                line.Quantity,
                line.UnitPrice,
                line.DiscountPercent,
                line.DiscountAmount,
                Optional = line.EstimateOptions?.Optional ?? false,
                Selected = line.EstimateOptions?.Selected ?? true,
                line.EstimateOptions?.UnitCost,
                line.EstimateOptions?.WorkRoleId,
                Frequency = line.EstimateOptions?.Recurrence?.Frequency.ToString(),
                line.EstimateOptions?.Recurrence?.TermMonths,
            }),
            Charges = (estimate.Charges ?? []).Select(charge => new { charge.Id, charge.Amount, charge.Percent }),
        };

        return JsonFingerprint.Compute(content);
    }
}
