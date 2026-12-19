using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Fingerprints what an estimate says (plan M10): the document a customer signs, and the offer an approver approves.
/// Both are SHA-256 hashes of a fixed projection, written as lowercase hexadecimal, so the same content always gives the
/// same hash and a change to it gives another.
/// </summary>
public static class EstimateDocumentHash
{
    /// <summary>
    /// Returns the fingerprint of the document the customer is asked to accept: its number, dates, customer, lines in
    /// order with what the customer chose, charges, taxes, one-time and recurring totals, deposit, notes and terms.
    /// Costs are never part of it.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>The SHA-256 of the document, as lowercase hexadecimal.</returns>
    public static string ComputeDocument(Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        var content = new
        {
            estimate.Number,
            estimate.Revision,
            estimate.IssueDate,
            estimate.ExpiryDate,
            estimate.Currency,
            estimate.PricesIncludeTax,
            Party = estimate.BillTo?.Party.ToString(),
            Name = estimate.BillTo?.Contact?.Name,
            Email = estimate.BillTo?.Contact?.Email,
            Lines = (estimate.Lines ?? []).Select(line => new
            {
                line.Id,
                Kind = line.Kind.ToString(),
                line.ProductId,
                line.Name,
                line.Description,
                line.Quantity,
                line.Unit,
                line.UnitPrice,
                line.DiscountPercent,
                line.DiscountAmount,
                line.Net,
                line.TaxAmount,
                line.Total,
                Optional = line.EstimateOptions?.Optional ?? false,
                Selected = line.EstimateOptions?.Selected ?? true,
                Frequency = line.EstimateOptions?.Recurrence?.Frequency.ToString(),
                TermMonths = line.EstimateOptions?.Recurrence?.TermMonths,
            }),
            Charges = (estimate.Charges ?? []).Select(charge => new { charge.Id, charge.Name, charge.Amount, charge.Percent }),
            Taxes = (estimate.Taxes ?? []).Select(tax => new { tax.Name, tax.Rate, tax.TaxableAmount, tax.TaxAmount }),
            estimate.Totals?.Subtotal,
            estimate.Totals?.DiscountTotal,
            estimate.Totals?.TaxTotal,
            estimate.Totals?.Total,
            Recurring = (estimate.RecurringTotals ?? []).Select(total => new { Frequency = total.Frequency.ToString(), total.Total }),
            estimate.DepositPercent,
            estimate.DepositAmount,
            estimate.Notes,
            estimate.Terms,
        };

        return Hash(content);
    }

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

    /// <summary>
    /// Returns the hash an IP address is kept as on a signature: the SHA-256 of the estimate's id and the address, so the
    /// address can be checked against a known one but is not stored.
    /// </summary>
    /// <param name="estimateId">The estimate's id.</param>
    /// <param name="ipAddress">The address.</param>
    /// <returns>The hash, or <see langword="null"/> when there is no address.</returns>
    public static string HashIpAddress(string estimateId, string ipAddress)
        => string.IsNullOrWhiteSpace(ipAddress)
            ? null
            : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"estimate-signature|{estimateId}|{ipAddress.Trim()}")));

    private static string Hash(object content)
        => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(content)));
}
