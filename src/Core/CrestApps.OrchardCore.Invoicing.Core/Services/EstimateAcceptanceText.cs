using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Writes what an estimate says as one text, which the evidence of its acceptance keeps with its SHA-256. The fields and
/// their names are written out here, not taken from the models: a field added to a model later never changes what an
/// acceptance looks like. Anyone can check an acceptance from the evidence alone, without the estimate.
/// </summary>
/// <remarks>
/// Never change what a version writes. To write something else, add the next version and keep <see cref="Format"/> in step;
/// acceptances kept before stay as they are, because their text is kept, not made again.
/// </remarks>
public static class EstimateAcceptanceText
{
    /// <summary>
    /// The name and version of the format, kept as <c>AssentEvidence.DocumentFormat</c>.
    /// </summary>
    public const string Format = "estimate/1";

    private static readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
        NewLine = "\n",

        // Kept to be read by a person; it is never written into a page unencoded.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Writes everything the customer reads on an estimate: its number and revision, dates, currency, parties, purchase
    /// order, reference, lines, charges, taxes, totals, deposit, notes, terms and footer.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>The text.</returns>
    public static string Write(Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        var content = new JsonObject
        {
            ["format"] = Format,
            ["number"] = estimate.Number,
            ["revision"] = estimate.Revision,
            ["issueDate"] = Date(estimate.IssueDate),
            ["expiryDate"] = Date(estimate.ExpiryDate),
            ["currency"] = estimate.Currency,
            ["pricesIncludeTax"] = estimate.PricesIncludeTax,
            ["issuer"] = Issuer(estimate.Issuer),
            ["billTo"] = Party(estimate.BillTo),
            ["purchaseOrderNumber"] = estimate.PurchaseOrderNumber,
            ["reference"] = estimate.Reference,
            ["lines"] = new JsonArray([.. (estimate.Lines ?? []).Select(Line)]),
            ["charges"] = new JsonArray([.. (estimate.Charges ?? []).Select(Charge)]),
            ["taxes"] = new JsonArray([.. (estimate.Taxes ?? []).Select(Tax)]),
            ["totals"] = Totals(estimate.Totals),
            ["depositPercent"] = Number(estimate.DepositPercent),
            ["depositAmount"] = Number(estimate.DepositAmount),
            ["notes"] = estimate.Notes,
            ["terms"] = estimate.Terms,
            ["footer"] = estimate.Footer,
        };

        return content.ToJsonString(_options);
    }

    private static JsonObject Issuer(DocumentIssuer issuer)
        => issuer is null
            ? null
            : new JsonObject
            {
                ["name"] = issuer.Name,
                ["address"] = Address(issuer.Address),
                ["taxId"] = issuer.TaxId,
                ["email"] = issuer.Email,
                ["phone"] = issuer.Phone,
                ["website"] = issuer.Website,
            };

    private static JsonObject Party(DocumentParty party)
        => party is null
            ? null
            : new JsonObject
            {
                ["kind"] = party.Party.Kind,
                ["id"] = party.Party.Id,
                ["name"] = party.Contact?.Name,
                ["email"] = party.Contact?.Email,
                ["phone"] = party.Contact is { Phone.HasValue: true } contact ? contact.Phone.ToString() : null,
                ["address"] = Address(party.Contact?.Address),
                ["shippingAddress"] = Address(party.ShippingAddress),
                ["taxId"] = party.TaxId,
                ["taxTreatment"] = party.TaxTreatment.ToString(),
                ["exemptionReason"] = party.ExemptionReason,
            };

    private static JsonObject Address(Address address)
        => address is null
            ? null
            : new JsonObject
            {
                ["name"] = address.Name,
                ["company"] = address.Company,
                ["addressLine1"] = address.AddressLine1,
                ["addressLine2"] = address.AddressLine2,
                ["dependentLocality"] = address.DependentLocality,
                ["district"] = address.District,
                ["city"] = address.City,
                ["county"] = address.County,
                ["region"] = address.Region,
                ["postalCode"] = address.PostalCode,
                ["sortingCode"] = address.SortingCode,
                ["country"] = address.Country,
                ["phone"] = address.Phone,
            };

    private static JsonObject Line(DocumentLine line)
        => new()
        {
            ["kind"] = line.Kind.ToString(),
            ["sku"] = line.Sku,
            ["name"] = line.Name,
            ["description"] = line.Description,
            ["quantity"] = Number(line.Quantity),
            ["unit"] = line.Unit,
            ["unitPrice"] = Number(line.UnitPrice),
            ["discountPercent"] = Number(line.DiscountPercent),
            ["discountAmount"] = Number(line.DiscountAmount),
            ["serviceStart"] = Date(line.ServiceStart),
            ["serviceEnd"] = Date(line.ServiceEnd),
            ["net"] = Number(line.Net),
            ["documentDiscount"] = Number(line.DocumentDiscount),
            ["taxAmount"] = Number(line.TaxAmount),
            ["total"] = Number(line.Total),
        };

    private static JsonObject Charge(DocumentCharge charge)
        => new()
        {
            ["kind"] = charge.Kind.ToString(),
            ["name"] = charge.Name,
            ["percent"] = Number(charge.Percent),
            ["amount"] = Number(charge.Amount),
            ["net"] = Number(charge.Net),
            ["taxAmount"] = Number(charge.TaxAmount),
        };

    private static JsonObject Tax(DocumentTax tax)
        => new()
        {
            ["code"] = tax.Code,
            ["name"] = tax.Name,
            ["treatment"] = tax.Treatment.ToString(),
            ["rate"] = Number(tax.Rate),
            ["taxableAmount"] = Number(tax.TaxableAmount),
            ["taxAmount"] = Number(tax.TaxAmount),
            ["isCompound"] = tax.IsCompound,
            ["exemptionReason"] = tax.ExemptionReason,
        };

    private static JsonObject Totals(DocumentTotals totals)
        => totals is null
            ? null
            : new JsonObject
            {
                ["subtotal"] = Number(totals.Subtotal),
                ["discountTotal"] = Number(totals.DiscountTotal),
                ["chargeTotal"] = Number(totals.ChargeTotal),
                ["taxTotal"] = Number(totals.TaxTotal),
                ["roundingAmount"] = Number(totals.RoundingAmount),
                ["total"] = Number(totals.Total),
            };

    // A text, without the trailing zeros a decimal gains or loses when it is stored: 100.00 and 100 are one amount.
    private static string Number(decimal? value)
        => value?.ToString("0.############################", CultureInfo.InvariantCulture);

    private static string Date(DateOnly? value)
        => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
