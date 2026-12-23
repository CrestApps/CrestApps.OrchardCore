using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Core.Services;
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
    /// The agreement as it was frozen, without its days.
    /// </summary>
    public static Agreement ReadFrozen(ProposalOffer offer)
        => JsonSerializer.Deserialize<Agreement>(offer.AgreementJson, _json);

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

        var agreement = ReadFrozen(offer);
        var start = offer.StartDate ?? signedOn;

        agreement.ItemId = offer.AgreementId;
        agreement.StartDate = start;
        agreement.EndDate = offer.EndDate ?? LastDay(start, offer.TermMonths);
        agreement.SignedUtc = signedUtc;

        // Stamped when it is made: frozen is when the proposal was sent.
        agreement.CreatedUtc = default;

        foreach (var addition in agreement.Additions ?? [])
        {
            if ((offer.LineMonths ?? []).TryGetValue(addition.Id, out var months))
            {
                addition.End = LastDay(addition.Start > start ? addition.Start.Value : start, months);
            }
        }

        var billing = agreement.TryGet<AgreementBillingTerms>(out var found) ? found : new AgreementBillingTerms();

        // Said outright: a renewal carries the day its predecessor was billed from.
        billing.BillFrom = start;
        agreement.Put(billing);

        return agreement;
    }

    /// <summary>
    /// Makes the recurring lines of the agreement. One that renews a line keeps its ID, its cost, how it is billed and where
    /// its quantity comes from, so the period both agreements run in is billed once. A new one is billed for the days it runs.
    /// </summary>
    /// <param name="lines">The recurring lines of the estimate.</param>
    /// <param name="renewed">The lines of the agreement that is renewed, as a renewal takes them over.</param>
    /// <returns>The lines, in the same order.</returns>
    public static List<AgreementAddition> ToAdditions(IEnumerable<DocumentLine> lines, IReadOnlyList<AgreementAddition> renewed)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var left = (renewed ?? []).Where(addition => !string.IsNullOrEmpty(addition.Id)).ToList();
        var additions = new List<AgreementAddition>();

        foreach (var line in lines)
        {
            // A copy of a renewed line is a new line: two can't have one ID.
            var known = string.Equals(line.SourceType, ProposalsConstants.AgreementLineSource, StringComparison.Ordinal)
                ? left.Find(addition => string.Equals(addition.Id, line.SourceId, StringComparison.Ordinal))
                : null;

            if (known is not null)
            {
                left.Remove(known);
            }

            var addition = known is null
                ? new AgreementAddition { Id = Guid.NewGuid().ToString("n")[..12], ProRata = AdditionProRata.Daily }
                : JsonSerializer.Deserialize<AgreementAddition>(JsonSerializer.Serialize(known, _json), _json);

            addition.ProductId = line.ProductId;
            addition.Description = line.Name;
            addition.UnitPrice = UnitPriceOf(line);
            addition.TaxCategoryCode = line.TaxCategoryCode;
            addition.TaxTreatment = line.TaxTreatment;
            addition.TaxTreatmentReason = line.TaxTreatmentReason;
            addition.Frequency = line.EstimateOptions?.Recurrence?.Frequency switch
            {
                EstimateRecurringFrequency.Quarter => AdditionFrequency.Quarter,
                EstimateRecurringFrequency.Year => AdditionFrequency.Year,
                _ => AdditionFrequency.Month,
            };

            if (string.IsNullOrEmpty(addition.QuantitySource))
            {
                addition.Quantity = line.Quantity;
            }

            if (line.EstimateOptions?.Recurrence?.TermMonths is > 0)
            {
                addition.End = null;
            }

            additions.Add(addition);
        }

        return additions;
    }

    /// <summary>
    /// Gives the price of one unit with the line's discount taken off: an agreement's line has no discount of its own.
    /// </summary>
    /// <param name="line">The estimate's line.</param>
    /// <returns>The price, which times the quantity comes to the amount shown.</returns>
    public static decimal UnitPriceOf(DocumentLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (line.Quantity == 0m)
        {
            // A percentage comes off the price of each, however many are counted.
            return Math.Round(line.UnitPrice * (1m - (line.DiscountPercent ?? 0m) / 100m), 6, MidpointRounding.AwayFromZero);
        }

        var gross = line.Quantity * line.UnitPrice;
        var discount = line.DiscountAmount ?? (line.DiscountPercent is { } percent ? gross * percent / 100m : 0m);

        return Math.Round((gross - discount) / line.Quantity, 6, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Tells whether an agreement's line comes to what the estimate's line shows each period, before the tax is worked out:
    /// both are without tax, or both with it when the prices include tax.
    /// </summary>
    /// <param name="addition">The agreement's line.</param>
    /// <param name="line">The estimate's line.</param>
    /// <param name="currency">The currency.</param>
    /// <returns>Whether they are the same.</returns>
    public static bool ComesTo(AgreementAddition addition, DocumentLine line, string currency)
        => CurrencyScale.Round(line.Quantity * addition.UnitPrice, currency) == DocumentCalculator.AmountOf(line, currency);

    private static DateOnly? LastDay(DateOnly start, int? months)
        => months is { } count ? start.AddMonths(count).AddDays(-1) : null;
}
