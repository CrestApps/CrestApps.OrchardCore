using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Agreements.Billing;

/// <summary>
/// The revenue the Agreements Billing bridge knows of an agreement for its profitability: the invoices of its recurring
/// plan (recurring lines, net of tax) and the billed overage, milestones and top-ups it made.
/// </summary>
internal sealed class AgreementBillingProfitabilitySource : IAgreementProfitabilitySource
{
    private readonly IRecurringPlanManager _plans;
    private readonly IInvoiceManager _invoices;

    public AgreementBillingProfitabilitySource(IRecurringPlanManager plans, IInvoiceManager invoices)
    {
        _plans = plans;
        _invoices = invoices;
    }

    public async Task ContributeAsync(Agreement agreement, AgreementProfitabilityInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(input);

        if (!agreement.TryGet<AgreementBillingState>(out var state) || string.IsNullOrEmpty(state.RecurringPlanId)
            || await _plans.FindByIdAsync(state.RecurringPlanId, cancellationToken) is not { } plan)
        {
            return;
        }

        foreach (var run in plan.Runs ?? [])
        {
            if (string.IsNullOrEmpty(run.InvoiceId) || await _invoices.FindByIdAsync(run.InvoiceId, cancellationToken) is not { } invoice)
            {
                continue;
            }

            var billed = invoice.Status is not InvoiceStatus.Draft;
            input.Revenue.Add(new ProfitabilityRevenue("Addition", run.Occurrence, invoice.Totals.Subtotal - invoice.Totals.DiscountTotal, invoice.Currency, billed));
        }
    }
}
