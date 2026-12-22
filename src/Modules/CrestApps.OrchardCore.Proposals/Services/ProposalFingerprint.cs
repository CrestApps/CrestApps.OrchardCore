using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Signatures.Core.Services;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// The SHA-256 of every value a proposal becomes: its lines, totals, credits, dates and the whole agreement. It is printed
/// in the text the client signs, and worked out again before the agreement and the invoice are made. Whoever changes a value
/// of a signed proposal in the database gets nothing out of it.
/// </summary>
internal static class ProposalFingerprint
{
    // Changes when the text below does, so that an older fingerprint is worked out the old way.
    private const string Format = "proposal/1";

    private static readonly JsonSerializerOptions _options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Compute(Estimate estimate, ProposalOffer offer)
        => AssentHashing.Sha256(Write(estimate, offer));

    public static bool Matches(Estimate estimate, ProposalOffer offer)
        => offer is not null && AssentHashing.Matches(Write(estimate, offer), offer.Fingerprint);

    internal static string Write(Estimate estimate, ProposalOffer offer)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(offer);

        var content = new JsonObject
        {
            ["format"] = Format,
            ["id"] = estimate.ItemId,
            ["number"] = estimate.Number,
            ["revision"] = estimate.Revision,
            ["client"] = estimate.BillTo?.Party.ToString(),
            ["currency"] = estimate.Currency,
            ["pricesIncludeTax"] = estimate.PricesIncludeTax,
            ["issueDate"] = Date(estimate.IssueDate),
            ["expiryDate"] = Date(estimate.ExpiryDate),
            ["lines"] = new JsonArray([.. (estimate.Lines ?? []).Where(line => line is not null).Select(Line)]),
            ["charges"] = new JsonArray([.. (estimate.Charges ?? []).Where(charge => charge is not null).Select(charge => new JsonObject
            {
                ["kind"] = charge.Kind.ToString(),
                ["name"] = charge.Name,
                ["percent"] = Number(charge.Percent),
                ["amount"] = Number(charge.Amount),
                ["net"] = Number(charge.Net),
            })]),
            ["total"] = Number(estimate.Totals?.Total),
            ["taxTotal"] = Number(estimate.Totals?.TaxTotal),
            ["recurring"] = new JsonArray([.. (estimate.RecurringTotals ?? []).Select(total => new JsonObject
            {
                ["frequency"] = total.Frequency.ToString(),
                ["total"] = Number(total.Total),
            })]),
            ["credits"] = new JsonArray([.. (estimate.PrepaymentCredits ?? []).Select(credit => new JsonObject
            {
                ["invoice"] = credit.InvoiceId,
                ["amount"] = Number(credit.Amount),
            })]),
            ["onAcceptance"] = estimate.OnAcceptance.ToString(),
            ["depositPercent"] = Number(estimate.DepositPercent),
            ["depositAmount"] = Number(estimate.DepositAmount),
            ["terms"] = estimate.Terms,
            ["section"] = offer.SectionId,
            ["agreementId"] = offer.AgreementId,
            ["agreement"] = offer.AgreementJson,
            ["startDate"] = Date(offer.StartDate),
            ["endDate"] = Date(offer.EndDate),
            ["termMonths"] = offer.TermMonths,
            ["lineMonths"] = new JsonArray([.. (offer.LineMonths ?? []).OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new JsonObject
            {
                ["line"] = pair.Key,
                ["months"] = pair.Value,
            })]),
            ["renews"] = offer.RenewsAgreementId,
            ["waiver"] = offer.WaiverDocumentId,
            ["issueFirstInvoice"] = offer.IssueFirstInvoice,
            ["firstInvoiceTotal"] = Number(offer.FirstInvoiceTotal),
        };

        return content.ToJsonString(_options);
    }

    private static JsonObject Line(DocumentLine line)
        => new()
        {
            ["id"] = line.Id,
            ["kind"] = line.Kind.ToString(),
            ["product"] = line.ProductId,
            ["name"] = line.Name,
            ["description"] = line.Description,
            ["quantity"] = Number(line.Quantity),
            ["unit"] = line.Unit,
            ["unitPrice"] = Number(line.UnitPrice),
            ["discountPercent"] = Number(line.DiscountPercent),
            ["discountAmount"] = Number(line.DiscountAmount),
            ["net"] = Number(line.Net),
            ["tax"] = Number(line.TaxAmount),
            ["total"] = Number(line.Total),
            ["frequency"] = line.EstimateOptions?.Recurrence?.Frequency.ToString(),
            ["months"] = line.EstimateOptions?.Recurrence?.TermMonths,
        };

    // Without the trailing zeros a decimal gains or loses when it is stored: 100.00 and 100 are one amount.
    private static string Number(decimal? value)
        => value?.ToString("0.############################", CultureInfo.InvariantCulture);

    private static string Date(DateOnly? value)
        => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
