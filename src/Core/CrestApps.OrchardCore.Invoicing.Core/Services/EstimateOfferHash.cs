using System.Security.Cryptography;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Fingerprints the offer an approver approves, so a change to it after the approval asks for a new one. What a customer
/// accepts is kept by the evidence of the acceptance instead (<see cref="EstimateAcceptanceText"/>).
/// </summary>
public static class EstimateOfferHash
{
    /// <summary>
    /// Returns the fingerprint of what decides the margin and the discount of an estimate: its currency, customer,
    /// lines with their prices, discounts, costs and choices, and its charges. An approval holds for that offer only.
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
                line.Quantity,
                line.UnitPrice,
                line.DiscountPercent,
                line.DiscountAmount,
                Optional = line.EstimateOptions?.Optional ?? false,
                Selected = line.EstimateOptions?.Selected ?? true,
                line.EstimateOptions?.UnitCost,
                Frequency = line.EstimateOptions?.Recurrence?.Frequency.ToString(),
            }),
            Charges = (estimate.Charges ?? []).Select(charge => new { charge.Id, charge.Amount, charge.Percent }),
        };

        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(content)));
    }
}
