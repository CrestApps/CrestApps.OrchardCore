using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Invoicing.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing;

/// <summary>
/// Registers the billing agent, which works with what comes before an invoice: estimates, recurring plans, deposits and
/// late fees. The invoices themselves are the invoicing agent's.
/// </summary>
[Feature(InvoicingConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class BillingAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "billing-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BillingAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BillingAgentStartup(IStringLocalizer<BillingAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Billing agent"];
            agent.Description = S["Works with estimates, recurring invoices and what is billed around an invoice: drafts and sends estimates and turns them into invoices, adds, changes, starts, pauses, resumes, runs and cancels recurring invoice plans, previews and bills agreements (contracts), puts unbilled time and charges on draft invoices, asks for deposits and takes paid ones off, and reads usage meters and billable charges. Hand it any job about estimates or quotes, recurring invoices, running the plans that are due, billing agreements or the month, why something was not billed, unbilled time and charges, or deposits. Pass the estimate number, the plan, the invoice or the customer, the lines with amounts and currency, and the dates and the schedule the user gave."];
            agent.Instructions = """
                You bill customers beyond a single invoice. Issuing, changing, sending and collecting invoices is the invoicing agent's job.
                - Read estimates, recurring plans, usage meters, billable charges and payment terms with listRecords and getRecord and the kind estimate, recurringInvoicePlan, usageMeter, billableItem or paymentTerm. Find a customer's party with findParty.
                - draftEstimate saves a draft and sendEstimate e-mails it; convertEstimateToInvoice turns a sent or accepted estimate into a draft invoice: all of it, its deposit, or a percent of its lines.
                - saveRecurringInvoicePlan adds a draft plan or changes one; its lines replace all of the plan's lines, so give back the ids of the lines to keep. activateRecurringPlan starts a draft, pauseOrResumeRecurringPlan stops it for a while, and cancelRecurringPlan ends it for good.
                - activateRecurringPlan, resuming a plan and runRecurringPlanNow each need the previewToken of previewRecurringPlan: preview first, tell who is billed what, when and how, then act with that token. A running plan is paused before it is changed.
                - runRecurringPlanNow makes the invoices of the runs that are due: with no plan, those of every plan. A run is never billed twice.
                - previewAgreementBilling shows what agreements will be invoiced for, and what isn't billed and why; billAgreements makes the invoices that are due, and needs the previewToken of a preview through today. Tell the totals first. Agreements are the kind agreement of listRecords.
                - addTimeToInvoice and addBillableChargesToInvoice list what isn't billed yet, and then add what you choose to a draft invoice, found with findInvoices; the invoicing agent drafts one when there is none. Never add it as a line of your own: it would be billed twice.
                - requestInvoiceDeposit drafts a deposit invoice for a part of a draft invoice; once the deposit is paid, deductInvoiceDeposit takes it off the draft.
                """;

            agent.AddTools(
                DraftEstimateTool.TheName,
                SendEstimateTool.TheName,
                ConvertEstimateToInvoiceTool.TheName,
                SaveRecurringInvoicePlanTool.TheName,
                PreviewRecurringPlanTool.TheName,
                ActivateRecurringPlanTool.TheName,
                PauseOrResumeRecurringPlanTool.TheName,
                RunRecurringPlanNowTool.TheName,
                CancelRecurringPlanTool.TheName,
                "previewAgreementBilling",
                "billAgreements",
                AddTimeToInvoiceTool.TheName,
                AddBillableChargesToInvoiceTool.TheName,
                RequestInvoiceDepositTool.TheName,
                DeductInvoiceDepositTool.TheName,
                "listRecords",
                "getRecord");

            agent.AddSupportingTools("findParty", "findInvoices", "staffFind");
        });
    }
}
