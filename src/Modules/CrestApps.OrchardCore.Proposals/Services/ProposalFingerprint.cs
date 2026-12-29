using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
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
    // Changes when the text below does, so that an older fingerprint is worked out the old way: the first one didn't hold
    // where the agreement has personal data, and left out the parts of modules altogether.
    private const string Format = "proposal/2";
    private const string FirstFormat = "proposal/1";

    private static readonly JsonSerializerOptions _options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Works out the fingerprint of an offer whose every value is set, and writes it on the offer.
    /// </summary>
    public static void Seal(Estimate estimate, ProposalOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);

        offer.AgreementSha256 = offer.AgreementJson is null ? null : AssentHashing.Sha256(offer.AgreementJson);
        offer.Fingerprint = AssentHashing.Sha256(Write(estimate, offer));
    }

    /// <summary>
    /// Whether an offer still says what it was sealed with. Once its signer was erased, the agreement's names and notes, and
    /// the places where its parts held personal data, are no longer compared; everything else always is.
    /// </summary>
    public static bool Matches(Estimate estimate, ProposalOffer offer)
        => offer is not null
            && (offer.AgreementJson is null || IsErased(offer) || AssentHashing.Matches(offer.AgreementJson, offer.AgreementSha256))
            && AssentHashing.Matches(Write(estimate, offer), offer.Fingerprint);

    // An erasure takes the signer out of the offer as well, so the date alone turns nothing off.
    private static bool IsErased(ProposalOffer offer)
        => offer.AgreementErasedUtc is not null && offer.Signer is null or { Email: null or "", Party.IsEmpty: true };

    /// <summary>
    /// What an erasure leaves of an agreement: the personal data as it was erased, and everything that was agreed as it was
    /// signed. A name that is also in the terms, such as that of a visit, stays there.
    /// </summary>
    /// <param name="offer">The offer, with the agreement as it was signed.</param>
    /// <param name="erasedJson">The agreement without the person.</param>
    public static string KeepTerms(ProposalOffer offer, string erasedJson)
    {
        ArgumentNullException.ThrowIfNull(offer);

        // An offer of before this was kept leaves all its parts out of the comparison.
        if (offer.AgreementPersonalPaths is not { } paths || JsonNode.Parse(offer.AgreementJson) is not JsonObject agreement || JsonNode.Parse(erasedJson) is not JsonObject erased)
        {
            return erasedJson;
        }

        foreach (var path in PersonalPathsOf(agreement, paths))
        {
            Set(agreement, path, Get(erased, path)?.DeepClone());
        }

        return agreement.ToJsonString();
    }

    internal static string Write(Estimate estimate, ProposalOffer offer)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(offer);

        var content = new JsonObject
        {
            ["format"] = offer.AgreementJson is not null && offer.AgreementPersonalPaths is null ? FirstFormat : Format,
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
            ["agreement"] = TermsOf(offer),
            ["agreementSha256"] = offer.AgreementSha256,
            ["startDate"] = Date(offer.StartDate),
            ["endDate"] = Date(offer.EndDate),
            ["termMonths"] = offer.TermMonths,
            ["lineMonths"] = new JsonArray([.. (offer.LineMonths ?? []).OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new JsonObject
            {
                ["line"] = pair.Key,
                ["months"] = pair.Value,
            })]),
            ["recurringCharges"] = new JsonArray([.. (offer.Charges ?? []).Select(charge => new JsonObject
            {
                ["line"] = charge.LineId,
                ["count"] = charge.Count,
                ["first"] = Number(charge.First),
                ["last"] = Number(charge.Last),
                ["net"] = Number(charge.Net),
                ["tax"] = Number(charge.Tax),
                ["total"] = Number(charge.Total),
            })]),
            ["renews"] = offer.RenewsAgreementId,
            ["waiver"] = offer.WaiverDocumentId,
            ["issueFirstInvoice"] = offer.IssueFirstInvoice,
            ["firstInvoiceTotal"] = Number(offer.FirstInvoiceTotal),
        };

        return content.ToJsonString(_options);
    }

    private static JsonObject Line(DocumentLine line)
    {
        var content = new JsonObject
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

        // Only on an optional line, so the fingerprint of an offer without one stays what it was before there were any.
        if (line.EstimateOptions is { Optional: true } options)
        {
            content["choice"] = options.Selected ? "included" : "leftOut";
        }

        return content;
    }

    // The agreement without what an erasure may change, and where that is.
    private static JsonObject TermsOf(ProposalOffer offer)
    {
        if (offer.AgreementJson is null || JsonNode.Parse(offer.AgreementJson) is not JsonObject agreement)
        {
            return null;
        }

        foreach (var path in PersonalPathsOf(agreement, offer.AgreementPersonalPaths ?? []))
        {
            Set(agreement, path, null);
        }

        if (offer.AgreementPersonalPaths is { } paths)
        {
            agreement["personal"] = new JsonArray([.. paths.Select(path => (JsonNode)path)]);
        }
        else if (agreement[nameof(Agreement.Properties)] is JsonObject properties)
        {
            foreach (var part in properties.Select(property => property.Key).Where(name => name != nameof(AgreementBillingTerms)).ToArray())
            {
                properties.Remove(part);
            }
        }

        return agreement;
    }

    // The names and notes people write on an agreement, and where its parts hold personal data.
    private static List<string[]> PersonalPathsOf(JsonObject agreement, IEnumerable<string> partPaths)
    {
        List<string[]> paths = [[nameof(Agreement.Name)], [nameof(Agreement.Notes)]];

        paths.AddRange(Items(agreement, nameof(Agreement.Additions), nameof(AgreementAddition.Description)));
        paths.AddRange(Items(agreement, nameof(Agreement.Entitlements), nameof(AgreementEntitlement.Name)));
        paths.AddRange(partPaths.Select(path => path.Split('/')[1..].Select(name => name.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal)).Prepend(nameof(Agreement.Properties)).ToArray()));

        return paths;
    }

    private static IEnumerable<string[]> Items(JsonObject agreement, string list, string name)
        => Enumerable.Range(0, (agreement[list] as JsonArray)?.Count ?? 0).Select(i => new[] { list, i.ToString(CultureInfo.InvariantCulture), name });

    private static JsonNode Get(JsonNode node, IEnumerable<string> path)
    {
        foreach (var name in path)
        {
            node = node switch
            {
                JsonObject values => values[name],
                JsonArray items when int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var i) && i < items.Count => items[i],
                _ => null,
            };
        }

        return node;
    }

    // Without a value the name goes, so that one that is empty and one that isn't there are the same.
    private static void Set(JsonObject agreement, string[] path, JsonNode value)
    {
        switch (Get(agreement, path[..^1]))
        {
            case JsonObject values when value is null:
                values.Remove(path[^1]);
                break;
            case JsonObject values:
                values[path[^1]] = value;
                break;
            case JsonArray items when int.TryParse(path[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var i) && i < items.Count:
                items[i] = value;
                break;
        }
    }

    // Without the trailing zeros a decimal gains or loses when it is stored: 100.00 and 100 are one amount.
    private static string Number(decimal? value)
        => value?.ToString("0.############################", CultureInfo.InvariantCulture);

    private static string Date(DateOnly? value)
        => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
