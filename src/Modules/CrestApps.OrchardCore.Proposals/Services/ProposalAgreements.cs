using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Proposals.Models;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Writes the agreement of a proposal into its offer, and reads it back once the client signed.
/// </summary>
internal static class ProposalAgreements
{
    private static readonly JsonSerializerOptions _json = new();

    public static string Write(Agreement agreement)
        => JsonSerializer.Serialize(agreement, _json);

    /// <summary>
    /// The agreement a client signed, with its days. A new one each time: whoever saves it changes it.
    /// </summary>
    public static Agreement Read(ProposalOffer offer, DateOnly signedOn, DateTime? signedUtc)
    {
        ArgumentNullException.ThrowIfNull(offer);

        if (string.IsNullOrEmpty(offer.AgreementJson))
        {
            return null;
        }

        var agreement = JsonSerializer.Deserialize<Agreement>(offer.AgreementJson, _json);
        var start = offer.StartDate ?? signedOn;

        agreement.ItemId = offer.AgreementId;
        agreement.StartDate = start;
        agreement.EndDate = offer.EndDate ?? LastDay(start, offer.TermMonths);
        agreement.SignedUtc = signedUtc;

        foreach (var addition in agreement.Additions ?? [])
        {
            if ((offer.LineMonths ?? []).TryGetValue(addition.Id, out var months))
            {
                addition.End = LastDay(start, months);
            }
        }

        var billing = agreement.TryGet<AgreementBillingTerms>(out var found) ? found : new AgreementBillingTerms();

        // Said outright: a renewal carries the day its predecessor was billed from.
        billing.BillFrom = start;
        agreement.Put(billing);

        return agreement;
    }

    /// <summary>
    /// The agreement's lines for the recurring lines of a proposal.
    /// </summary>
    public static List<AgreementAddition> ToAdditions(IEnumerable<DocumentLine> lines, IReadOnlyList<AgreementAddition> renewed)
        => [.. lines.Select(line => new AgreementAddition
        {
            Id = Guid.NewGuid().ToString("n")[..12],
            ProductId = line.ProductId,
            Description = line.Name,
            Quantity = line.Quantity,
            UnitPrice = UnitPriceOf(line),
            // What the service costs is known only for a line that is renewed. The client never sees it.
            UnitCost = RenewedOf(line, renewed)?.UnitCost ?? 0m,
            Frequency = line.EstimateOptions?.Recurrence?.Frequency switch
            {
                EstimateRecurringFrequency.Quarter => AdditionFrequency.Quarter,
                EstimateRecurringFrequency.Year => AdditionFrequency.Year,
                _ => AdditionFrequency.Month,
            },
            Timing = RenewedOf(line, renewed)?.Timing ?? AdditionTiming.Advance,
            ProRata = RenewedOf(line, renewed)?.ProRata ?? AdditionProRata.None,
        })];

    /// <summary>
    /// The price each of a line after its own discount.
    /// </summary>
    public static decimal UnitPriceOf(DocumentLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (line.Quantity == 0m)
        {
            return line.UnitPrice;
        }

        var gross = line.Quantity * line.UnitPrice;
        var discount = line.DiscountAmount ?? (line.DiscountPercent is { } percent ? gross * percent / 100m : 0m);

        return Math.Round((gross - discount) / line.Quantity, 6, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Whether an agreement's line comes to what the proposal says it does.
    /// </summary>
    public static bool ComesTo(AgreementAddition addition, DocumentLine line, string currency)
        => CurrencyScale.Round(addition.Quantity * addition.UnitPrice, currency) == CurrencyScale.Round(line.Net, currency);

    private static DateOnly? LastDay(DateOnly start, int? months)
        => months is { } count ? start.AddMonths(count).AddDays(-1) : null;

    private static AgreementAddition RenewedOf(DocumentLine line, IReadOnlyList<AgreementAddition> renewed)
        => (renewed ?? []).FirstOrDefault(addition =>
            string.Equals(addition.Description, line.Name, StringComparison.Ordinal) &&
            string.Equals(addition.ProductId, line.ProductId, StringComparison.Ordinal));
}
