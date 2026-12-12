using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Agreements.Billing;

/// <summary>
/// Turns an accepted estimate's recurring section into a draft agreement (plan M09 J): the lines after a section line
/// whose name starts with "Recurring", up to the next section, become monthly recurring lines billed in advance.
/// </summary>
internal sealed class AgreementEstimateConversionTarget : IEstimateConversionTarget
{
    private readonly IAgreementManager _agreements;

    public AgreementEstimateConversionTarget(IAgreementManager agreements)
    {
        _agreements = agreements;
    }

    public string Name => AgreementsConstants.RecordKind;

    public bool CanConvert(Estimate estimate)
        => estimate?.BillTo?.Party is { Kind: PartyKinds.Account } party && !party.IsEmpty && RecurringLines(estimate).Count > 0;

    public async Task<string> ConvertAsync(Estimate estimate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        if (!CanConvert(estimate))
        {
            return null;
        }

        var agreement = await _agreements.NewAsync(cancellationToken: cancellationToken);
        agreement.Name = string.IsNullOrWhiteSpace(estimate.Reference) ? "Agreement from estimate " + estimate.Number : estimate.Reference;
        agreement.AccountId = estimate.BillTo.Party.Id;
        agreement.Kind = AgreementKinds.RecurringService;
        agreement.Currency = estimate.Currency;
        agreement.Status = AgreementStatus.Draft;
        agreement.Additions = [.. RecurringLines(estimate).Select(line => new AgreementAddition
        {
            Id = Guid.NewGuid().ToString("n")[..12],
            ProductId = line.ProductId,
            Description = line.Name,
            Quantity = line.Quantity,
            UnitPrice = line.UnitPrice,
            Frequency = AdditionFrequency.Month,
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

    internal static List<DocumentLine> RecurringLines(Estimate estimate)
    {
        var lines = new List<DocumentLine>();
        var inSection = false;

        foreach (var line in estimate.Lines ?? [])
        {
            if (line.Kind == DocumentLineKind.Section)
            {
                inSection = line.Name?.StartsWith("Recurring", StringComparison.OrdinalIgnoreCase) == true;

                continue;
            }

            if (inSection && line.Kind != DocumentLineKind.Text && line.Quantity > 0)
            {
                lines.Add(line);
            }
        }

        return lines;
    }
}

/// <summary>
/// Groups billable items by the agreement that made them, so an agreement's overage and milestones are invoiced
/// together.
/// </summary>
internal sealed class AgreementInvoiceGroupingPolicy : IInvoiceGroupingPolicy
{
    public string Name => AgreementsConstants.RecordKind;

    public string GroupKeyOf(BillableItem item)
        => string.Equals(item?.SourceType, AgreementBillingService.SourceType, StringComparison.Ordinal) ? AgreementsConstants.RecordKind + ":" + item.SourceId : null;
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

        var validation = await _billableItems.ValidateAsync(item, cancellationToken);

        if (!validation.Succeeded)
        {
            return string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
        }

        await _billableItems.CreateAsync(item, cancellationToken);

        return null;
    }
}
