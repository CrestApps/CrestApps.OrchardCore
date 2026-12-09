using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Recurring;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Reads a recurring invoice plan into its editor's form and writes the form back onto the plan, as the recurring plan
/// pages do; the <c>saveRecurringInvoicePlan</c> AI tool writes through it too, so a plan saved from the chat is cleaned,
/// scheduled and priced the same way.
/// </summary>
internal static class RecurringPlanDraftEditor
{
    /// <summary>
    /// Fills the editor's form from a plan.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The form.</returns>
    public static RecurringPlanEditViewModel Build(RecurringPlan plan)
    {
        var (frequency, interval, customRule) = RecurringSchedule.Read(plan.Rule);
        var model = new RecurringPlanEditViewModel
        {
            ItemId = plan.ItemId,
            Name = plan.Name,
            Frequency = frequency,
            Interval = interval,
            CustomRule = customRule,
            StartDate = plan.StartDate,
            EndDate = plan.EndDate,
            MaxRuns = plan.MaxRuns,
            Mode = plan.Mode,
            PriceIncreasePercent = plan.PriceIncreasePercent,
            PriceIncreaseEveryRuns = plan.PriceIncreaseEveryRuns,
            BillUnbilledCharges = plan.BillUnbilledCharges,
            BillTo = plan.BillTo?.Party.IsEmpty == false ? plan.BillTo.Party.ToString() : null,
            ContactName = plan.BillTo?.Contact?.Name,
            ContactEmail = plan.BillTo?.Contact?.Email,
            Currency = plan.Currency,
            PaymentTermId = plan.PaymentTermId,
            PurchaseOrderNumber = plan.PurchaseOrderNumber,
            Reference = plan.Reference,
            PricesIncludeTax = plan.PricesIncludeTax,
            Notes = plan.Notes,
            Terms = plan.Terms,
            Footer = plan.Footer,
            InternalNote = plan.InternalNote,
            Totals = plan.Totals,
            Taxes = plan.Taxes ?? [],
            Lines = InvoiceDraftEditor.BuildLines(plan.Lines),
        };

        InvoiceDraftEditor.AddBlankRowWhenEmpty(model.Lines);

        foreach (var charge in plan.UsageCharges ?? [])
        {
            model.UsageCharges.Add(new RecurringUsageChargeEditViewModel
            {
                MeterId = charge.MeterId,
                Name = charge.Name,
                TierMode = charge.TierMode,
                TaxCategoryCode = charge.TaxCategoryCode,
                Tiers = [.. charge.Tiers.Select(tier => new UsageTierEditViewModel { UpTo = tier.UpTo, UnitPrice = tier.UnitPrice })],
            });
        }

        return model;
    }

    /// <summary>
    /// Writes the editor's form onto a plan. A running plan's next run moves along a changed schedule.
    /// </summary>
    /// <param name="model">The form.</param>
    /// <param name="plan">The plan.</param>
    public static void Apply(RecurringPlanEditViewModel model, RecurringPlan plan)
    {
        plan.Name = Clean(model.Name);
        plan.Rule = RecurringSchedule.BuildRule(model.Frequency, Math.Clamp(model.Interval, 1, 99), model.CustomRule);
        plan.StartDate = model.StartDate;
        plan.EndDate = model.EndDate;
        plan.MaxRuns = model.MaxRuns is > 0 ? model.MaxRuns : null;
        plan.Mode = model.Mode;
        plan.PriceIncreasePercent = model.PriceIncreasePercent is > 0m ? model.PriceIncreasePercent : null;
        plan.PriceIncreaseEveryRuns = model.PriceIncreaseEveryRuns is > 0 ? model.PriceIncreaseEveryRuns : null;
        plan.BillUnbilledCharges = model.BillUnbilledCharges;
        plan.BillTo ??= new DocumentParty();
        plan.BillTo.Party = PartyRef.TryParse(model.BillTo?.Trim(), out var party) ? party : default;
        plan.BillTo.Contact = (plan.BillTo.Contact ?? new ContactInfo()) with { Name = Clean(model.ContactName), Email = Clean(model.ContactEmail) };
        plan.Currency = Clean(model.Currency)?.ToUpperInvariant();
        plan.PaymentTermId = Clean(model.PaymentTermId);
        plan.PurchaseOrderNumber = Clean(model.PurchaseOrderNumber);
        plan.Reference = Clean(model.Reference);
        plan.PricesIncludeTax = model.PricesIncludeTax;
        plan.Notes = Clean(model.Notes);
        plan.Terms = Clean(model.Terms);
        plan.Footer = Clean(model.Footer);
        plan.InternalNote = Clean(model.InternalNote);

        InvoiceDraftEditor.ApplyLines(model.Lines, plan, keepText: false);

        // The usage charges are kept as they were when Invoicing Billing is off and the editor did not show them.
        if (model.Meters is not null || model.UsageCharges.Count > 0)
        {
            plan.UsageCharges = [.. model.UsageCharges
                .Where(charge => !string.IsNullOrEmpty(charge.MeterId))
                .Select(charge => new RecurringUsageCharge
                {
                    MeterId = charge.MeterId,
                    Name = Clean(charge.Name),
                    TierMode = charge.TierMode,
                    TaxCategoryCode = Clean(charge.TaxCategoryCode),
                    Tiers = [.. (charge.Tiers ?? [])
                        .Where(tier => tier.UnitPrice is not null)
                        .Select(tier => new UsagePriceTier { UpTo = tier.UpTo, UnitPrice = tier.UnitPrice.Value })],
                })];
        }

        // A change to the schedule of a running plan moves its next run along the new rule.
        if (plan.Status == RecurringPlanStatus.Active && plan.NextRunDate is { } next)
        {
            plan.NextRunDate = DefaultRecurringPlanService.NextOnOrAfter(plan, next);
        }
    }

    /// <summary>
    /// Whether a plan can be deleted: only a draft. A plan that was started is canceled instead.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <returns><see langword="true"/> for a draft.</returns>
    public static bool CanDelete(RecurringPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        return plan.Status == RecurringPlanStatus.Draft;
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
