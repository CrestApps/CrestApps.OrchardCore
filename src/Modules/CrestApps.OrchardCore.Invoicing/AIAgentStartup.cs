using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.Invoicing.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing;

/// <summary>
/// Adds the Invoicing Agent while the Invoicing and AI features are on. The tools for statements, estimates and
/// recurring invoice plans join when their features are on.
/// </summary>
[Feature(InvoicingConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "invoicing-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Invoicing Agent"];
            agent.Description = S["Works with invoices and estimates: finds and reads invoices, sums what customers owe on open invoices, drafts and issues invoices, approves or rejects invoices waiting for approval, records payments, voids or writes off invoices, issues credit notes, emails invoice reminders and customer statements, drafts and sends estimates and turns them into invoices, pauses or resumes recurring invoice plans, and reads usage meters, billable items and late-fee policies. Hand it any job about invoices, receivables, overdue invoices, statements, estimates or quotes, or recurring invoices. Pass the invoice or estimate number, the customer, the lines with amounts and currency, the dates, and the reason the user gave."];
            agent.Instructions = """
                You work with the store's invoices, estimates and recurring invoice plans.
                - Find invoices with findInvoices and read one with getInvoice before you issue, approve or chase it; getInvoice shows what you may do with it now.
                - draftInvoice and draftEstimate only save drafts. issueInvoice numbers an invoice and posts what it totals as owed, or submits it for approval when its total needs approval.
                - recordInvoicePayment, voidInvoice and writeOffInvoice each need the previewToken from previewInvoiceAction, and issueCreditNote needs the token from previewCreditNote: preview first, tell what it would do, then run the action with that token.
                - decideInvoiceApproval is only for invoices waiting for approval: find them with findInvoices and the status pendingApproval.
                - sendInvoiceReminder emails one open invoice again with its pay link; sendInvoiceStatement emails a customer their open items or their activity over a period.
                - convertEstimateToInvoice turns a sent or accepted estimate into a draft invoice: all of it, its deposit, or a percent of its lines.
                - For estimates, recurring invoice plans, usage meters, billable items and late-fee policies, use listRecords and getRecord with the kind estimate, recurringInvoicePlan, usageMeter, billableItem or lateFeePolicy; listRecords with no kind lists the kinds.
                """;

            agent.AddTools(
                "findInvoices",
                GetInvoiceTool.TheName,
                "summarizeReceivables",
                "draftInvoice",
                IssueInvoiceTool.TheName,
                DecideInvoiceApprovalTool.TheName,
                PreviewInvoiceActionTool.TheName,
                RecordInvoicePaymentTool.TheName,
                "sendInvoiceReminder",
                SendInvoiceStatementTool.TheName,
                VoidInvoiceTool.TheName,
                WriteOffInvoiceTool.TheName,
                DraftEstimateTool.TheName,
                SendEstimateTool.TheName,
                ConvertEstimateToInvoiceTool.TheName,
                PreviewCreditNoteTool.TheName,
                IssueCreditNoteTool.TheName,
                PauseOrResumeRecurringPlanTool.TheName,
                "listRecords",
                "getRecord");
        });
    }
}
