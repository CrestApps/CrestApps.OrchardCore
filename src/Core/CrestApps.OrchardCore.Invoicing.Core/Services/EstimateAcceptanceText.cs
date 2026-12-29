using System.Globalization;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Writes what an estimate says as one text, which the evidence of its acceptance keeps with its SHA-256: its values, and
/// the document its page showed the customer, with what the template and other modules added to it. The fields and their
/// names are written out here, not taken from the models: a field added to a model later never changes what an acceptance
/// looks like. Anyone can check an acceptance from the evidence alone, without the estimate.
/// </summary>
/// <remarks>
/// Never change what a version writes. To write something else, add the next version and keep <see cref="Format"/> in step;
/// acceptances kept before stay as they are, because their text is kept, not made again. <c>estimate/1</c> had the values
/// without the document, and <c>estimate/2</c> didn't say which lines are optional and which of them were chosen.
/// </remarks>
public static class EstimateAcceptanceText
{
    /// <summary>
    /// The name and version of the format, kept as <c>AssentEvidence.DocumentFormat</c>.
    /// </summary>
    public const string Format = "estimate/3";

    private static readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
        NewLine = "\n",

        // Kept to be read by a person; it is never written into a page unencoded.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Writes the values of an estimate (its number and revision, dates, currency, parties, purchase order, reference,
    /// lines, charges, taxes, totals, deposit, notes, terms and footer) and the document the customer reads.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="document">The document its page shows, from <c>IInvoiceDocumentBuilder</c>.</param>
    /// <returns>The text.</returns>
    public static string Write(Estimate estimate, BusinessDocument document)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(document);

        var included = EstimateSections.IncludedLines(estimate).ToHashSet();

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
            ["lines"] = new JsonArray([.. (estimate.Lines ?? []).Where(line => line is not null).Select(line => Line(line, included.Contains(line)))]),
            ["charges"] = new JsonArray([.. (estimate.Charges ?? []).Select(Charge)]),
            ["taxes"] = new JsonArray([.. (estimate.Taxes ?? []).Select(Tax)]),
            ["totals"] = Totals(estimate.Totals),
            ["depositPercent"] = Number(estimate.DepositPercent),
            ["depositAmount"] = Number(estimate.DepositAmount),
            ["notes"] = estimate.Notes,
            ["terms"] = estimate.Terms,
            ["footer"] = estimate.Footer,
            ["document"] = Document(document),
        };

        return content.ToJsonString(_options);
    }

    // Everything the page prints but the status, which says how the estimate stands and not what it offers.
    private static JsonObject Document(BusinessDocument document)
    {
        var columns = (document.Columns ?? []).Where(column => column is not null).ToArray();

        return new JsonObject
        {
            ["title"] = document.Title,
            ["number"] = document.Number,
            ["watermark"] = document.Watermark,
            ["issuer"] = Party(document.Issuer),
            ["recipientTitle"] = document.RecipientTitle,
            ["recipient"] = Party(document.Recipient),
            ["shipToTitle"] = document.ShipToTitle,
            ["shipTo"] = Party(document.ShipTo),
            ["fields"] = new JsonArray([.. (document.Fields ?? []).Where(field => field is not null).Select(field => new JsonObject
            {
                ["label"] = field.Label,
                ["value"] = field.Value,
            })]),
            ["columns"] = new JsonArray([.. columns.Select(column => JsonValue.Create(column.Title))]),
            ["rows"] = new JsonArray([.. (document.Rows ?? []).Where(row => row is not null).Select(row => Row(row, columns))]),
            ["totals"] = new JsonArray([.. (document.Totals ?? []).Where(total => total is not null).Select(total => new JsonObject
            {
                ["label"] = total.Label,
                ["value"] = total.Value,
            })]),
            ["sections"] = new JsonArray([.. (document.Sections ?? []).Where(section => section is not null).Select(section => new JsonObject
            {
                ["title"] = section.Title,
                ["text"] = section.Text,
                ["imageSha256"] = section.Image is null ? null : Convert.ToHexStringLower(SHA256.HashData(section.Image)),
                ["imageDescription"] = section.ImageDescription,
            })]),
            ["footer"] = document.Footer,
        };
    }

    private static JsonObject Party(BusinessDocumentParty party)
        => party is null
            ? null
            : new JsonObject
            {
                ["name"] = party.Name,
                ["lines"] = new JsonArray([.. (party.Lines ?? []).Select(line => JsonValue.Create(line))]),
                ["taxId"] = party.TaxId,
                ["email"] = party.Email,
                ["phone"] = party.Phone,
                ["website"] = party.Website,
            };

    // The cells in the order of the columns. A heading or a note may have its text in a cell no column shows, which the page
    // prints across the row, so those cells follow by name.
    private static JsonObject Row(BusinessDocumentRow row, BusinessDocumentColumn[] columns)
    {
        var cells = row.Cells ?? new Dictionary<string, string>();
        var shown = columns.Select(column => column.Name is not null && cells.TryGetValue(column.Name, out var value) ? value : null);
        var others = cells
            .Where(cell => !columns.Any(column => string.Equals(column.Name, cell.Key, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(cell => cell.Key, StringComparer.Ordinal)
            .Select(cell => cell.Value);

        return new JsonObject
        {
            ["kind"] = row.Kind.ToString(),
            ["cells"] = new JsonArray([.. shown.Concat(others).Select(cell => JsonValue.Create(cell))]),
            ["detail"] = row.Detail,
        };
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

    // Whether the customer could leave the line or the section out, and whether it is in what they accept.
    private static JsonObject Line(DocumentLine line, bool isIncluded)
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
            ["optional"] = line.EstimateOptions?.Optional == true,
            ["included"] = isIncluded,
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
