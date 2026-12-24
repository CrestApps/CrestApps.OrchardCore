using System.Security.Cryptography;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Fingerprints the offer of an estimate an approver approves: the SHA-256 hash of a fixed projection, written as
/// lowercase hexadecimal, so the same content always gives the same hash and a change to it gives another. What a
/// customer accepts is kept as text with its own fingerprint (<see cref="EstimateAcceptanceText"/>).
/// </summary>
public static class EstimateDocumentHash
{
    /// <summary>
    /// Returns the fingerprint of what decides the margin and the discount of an estimate: its currency, customer,
    /// lines with their prices, discounts, costs and choices, and its charges. An approval holds for that offer only.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>The SHA-256 of the offer, as lowercase hexadecimal.</returns>
    public static string ComputeOffer(Estimate estimate)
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

        return Hash(content);
    }

    private static string Hash(object content)
        => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(content)));
}
