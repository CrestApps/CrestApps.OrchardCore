using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Turns a section of an accepted estimate into a draft agreement, for staff to complete and activate: the section's
/// recurring lines in the offer become the agreement's recurring lines, billed in advance at their frequency, with their
/// unit cost. A section whose heading starts with "Recurring" counts each of its lines as a monthly recurring line, as
/// estimates made before recurring lines did. A signed proposal makes its agreement with a target of its own, named
/// <c>Agreement</c>.
/// </summary>
internal sealed class AgreementEstimateConversionTarget : IEstimateConversionTarget
{
    private readonly IAgreementManager _agreements;

    public AgreementEstimateConversionTarget(IAgreementManager agreements)
    {
        _agreements = agreements;
    }

    public string Name => AgreementInvoicingConstants.DraftAgreementTarget;

    public bool CanConvert(Estimate estimate, EstimateSection section)
        => estimate?.BillTo?.Party is { Kind: PartyKinds.Account } party && !party.IsEmpty && section is not null && RecurringLines(section).Count > 0;

    public async Task<string> ConvertAsync(Estimate estimate, EstimateSection section, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        if (!CanConvert(estimate, section))
        {
            return null;
        }

        var agreement = await _agreements.NewAsync(cancellationToken: cancellationToken);
        agreement.Name = string.IsNullOrWhiteSpace(estimate.Reference)
            ? string.IsNullOrWhiteSpace(section.Title) ? "Agreement from estimate " + estimate.Number : $"{section.Title} ({estimate.Number})"
            : estimate.Reference;
        agreement.AccountId = estimate.BillTo.Party.Id;
        agreement.Kind = AgreementKinds.RecurringService;
        agreement.Currency = estimate.Currency;
        agreement.Status = AgreementStatus.Draft;
        agreement.Additions = [.. RecurringLines(section).Select(line => new AgreementAddition
        {
            Id = Guid.NewGuid().ToString("n")[..12],
            ProductId = line.ProductId,
            Description = line.Name,
            Quantity = line.Quantity,
            UnitPrice = DiscountedUnitPrice(line),
            UnitCost = line.EstimateOptions?.UnitCost ?? 0m,
            Frequency = line.EstimateOptions?.Recurrence?.Frequency switch
            {
                EstimateRecurringFrequency.Quarter => AdditionFrequency.Quarter,
                EstimateRecurringFrequency.Year => AdditionFrequency.Year,
                _ => AdditionFrequency.Month,
            },
            Timing = AdditionTiming.Advance,
        })];

        var validation = await _agreements.ValidateAsync(agreement, cancellationToken);

        if (!validation.Succeeded)
        {
            return null;
        }

        await _agreements.CreateAsync(agreement, cancellationToken);

        return AgreementsConstants.RecordKind + ":" + agreement.ItemId;
    }

    /// <summary>
    /// The price of one unit of an estimate line as the customer accepted it: less the line's own discount, so the
    /// agreement bills what was quoted.
    /// </summary>
    internal static decimal DiscountedUnitPrice(DocumentLine line)
    {
        if (line.Quantity == 0m)
        {
            return line.UnitPrice;
        }

        var gross = line.Quantity * line.UnitPrice;
        var lineDiscount = line.DiscountAmount ?? (line.DiscountPercent is { } percent ? gross * percent / 100m : 0m);

        // Only the line's own discount: the estimate's discounts and charges apply to its one-time lines, and its
        // recurring totals (what the customer accepted each period) are worked out without them.
        return Math.Round((gross - lineDiscount) / line.Quantity, 6, MidpointRounding.AwayFromZero);
    }

    internal static List<DocumentLine> RecurringLines(EstimateSection section)
    {
        var legacy = section.Title?.StartsWith("Recurring", StringComparison.OrdinalIgnoreCase) == true;

        return [.. section.IncludedLines.Where(line => line.Quantity > 0 && (line.Kind == DocumentLineKind.Recurring || legacy && line.HasAmount))];
    }
}
