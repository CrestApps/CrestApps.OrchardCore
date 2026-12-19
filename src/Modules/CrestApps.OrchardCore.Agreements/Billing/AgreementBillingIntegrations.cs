using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Agreements.Billing;

/// <summary>
/// Turns a section of an accepted estimate into a draft agreement (plan M09 J, M10): the section's recurring lines in the
/// offer become the agreement's recurring lines, billed in advance at their frequency, with their unit cost. A section
/// whose heading starts with "Recurring" counts each of its lines as a monthly recurring line, as estimates made before
/// recurring lines did.
/// </summary>
internal sealed class AgreementEstimateConversionTarget : IEstimateConversionTarget
{
    private readonly IAgreementManager _agreements;

    public AgreementEstimateConversionTarget(IAgreementManager agreements)
    {
        _agreements = agreements;
    }

    public string Name => AgreementsConstants.RecordKind;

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

/// <summary>
/// Groups billable items by their agreement (the agreement time and expenses were charged to, or the agreement whose
/// overage and milestones made them), so each agreement is invoiced on its own; items under no agreement are left to
/// the default grouping.
/// </summary>
internal sealed class AgreementInvoiceGroupingPolicy : IInvoiceGroupingPolicy
{
    public string Name => AgreementsConstants.RecordKind;

    public string GroupKeyOf(BillableItem item)
        => item is null
            ? null
            : !string.IsNullOrEmpty(item.AgreementId)
                ? AgreementsConstants.RecordKind + ":" + item.AgreementId
                : string.Equals(item.SourceType, AgreementBillingService.SourceType, StringComparison.Ordinal) ? AgreementsConstants.RecordKind + ":" + item.SourceId : null;
}

/// <summary>
/// Bills automatic and manual top-ups: a billable item of the top-up's price, made once per purchase.
/// </summary>
internal sealed class AgreementTopUpBillableCharger : IAgreementTopUpCharger
{
    private readonly IBillableItemManager _billableItems;

    public AgreementTopUpBillableCharger(IBillableItemManager billableItems)
    {
        _billableItems = billableItems;
    }

    public async Task<string> ChargeAsync(Agreement agreement, AgreementEntitlement entitlement, EntitlementPurchase purchase, decimal price, CancellationToken cancellationToken = default)
    {
        if (price <= 0)
        {
            return null;
        }

        if (string.IsNullOrEmpty(agreement.AccountId))
        {
            return "The agreement has no account to bill.";
        }

        var id = AgreementBillingService.ItemIdOf($"topup:{agreement.ItemId}:{entitlement.Id}:{purchase.Id}");

        if (await _billableItems.FindByIdAsync(id, cancellationToken) is not null)
        {
            return null;
        }

        var item = await _billableItems.NewAsync(cancellationToken: cancellationToken);
        item.ItemId = id;
        item.Party = new PartyRef(PartyKinds.Account, agreement.AccountId);
        item.Kind = DocumentLineKind.Fee;
        item.Date = purchase.From;
        item.Description = $"{agreement.Number} top-up {entitlement.Name ?? entitlement.Kind.ToString()}";
        item.Quantity = 1;
        item.UnitCost = price;
        item.Currency = agreement.Currency;
        item.SourceType = AgreementBillingService.SourceType;
        item.SourceId = agreement.ItemId;
        item.AgreementId = agreement.ItemId;

        var validation = await _billableItems.ValidateAsync(item, cancellationToken);

        if (!validation.Succeeded)
        {
            return string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
        }

        await _billableItems.CreateAsync(item, cancellationToken);

        return null;
    }
}
