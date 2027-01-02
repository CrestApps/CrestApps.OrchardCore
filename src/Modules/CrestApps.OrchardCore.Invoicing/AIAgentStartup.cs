using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.AI.Batches;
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
            agent.DisplayText = S["Invoicing agent"];
            agent.Description = S["Works with invoices: finds and reads invoices, sums what customers owe and reads a customer's statement, drafts, changes and deletes draft invoices, issues invoices, approves or rejects invoices waiting for approval, records payments and checks that came in for an invoice, revises, voids or writes off issued invoices, issues credit notes, and emails invoice reminders and customer statements. Hand it any job about an invoice, receivables, overdue invoices, a payment on an invoice, statements or credit notes. Estimates, recurring plans, unbilled time and charges, and deposits are the billing agent's; late fees are the transactions agent's. Pass the invoice number, the customer, the lines with amounts and currency, the dates, and the reason the user gave."];
            agent.Instructions = """
                You work with the store's invoices.
                - Find invoices with findInvoices and read one with getInvoice before you change, issue, approve or chase it; getInvoice shows what you may do with it now. findInvoices takes words of the customer's name, so look up the customer's party with findParty only for a statement or a new draft.
                - getCustomerStatement reads what a customer owes, or what they were charged and paid over a period; sendInvoiceStatement e-mails the same statement.
                - draftInvoice only saves a draft, and updateDraftInvoice changes one: its lines replace all of the draft's lines, so give back the ids of the lines to keep. issueInvoice numbers an invoice and posts what it totals as owed, or submits it for approval when its total needs approval.
                - An issued invoice never changes. reviseInvoice drafts its replacement while nothing was paid on it, which a person issues on its page: give the link. Otherwise correct it with a credit note.
                - recordInvoicePayment, voidInvoice and writeOffInvoice each need the previewToken from previewInvoiceAction, and issueCreditNote needs the token from previewCreditNote: preview first, tell what it would do, then run the action with that token.
                - decideInvoiceApproval is only for invoices waiting for approval: find them with findInvoices and the status pendingApproval.
                - sendInvoiceReminder emails one open invoice again with its pay link.
                - For more than one reminder, or more than one draft to issue, call prepareInvoiceBatch: it lists them all, and sendInvoiceReminder or issueInvoice then does the whole list with its previewToken after one question. Tell what was left out and why.
                - No reminder goes to a customer whose reminders are paused, or whose credit covers the invoice. Tell the user the reason, and use sendAnyway only when they still want it after that. Read each staffNote of the list first: leave out an invoice it says not to chase, such as one in dispute, and say so.
                """;

            agent.AddTools(
                "findInvoices",
                GetInvoiceTool.TheName,
                "summarizeReceivables",
                GetCustomerStatementTool.TheName,
                "draftInvoice",
                UpdateDraftInvoiceTool.TheName,
                DeleteDraftInvoiceTool.TheName,
                IssueInvoiceTool.TheName,
                DecideInvoiceApprovalTool.TheName,
                ReviseInvoiceTool.TheName,
                PreviewInvoiceActionTool.TheName,
                RecordInvoicePaymentTool.TheName,
                VoidInvoiceTool.TheName,
                WriteOffInvoiceTool.TheName,
                PreviewCreditNoteTool.TheName,
                IssueCreditNoteTool.TheName,
                PrepareInvoiceBatchTool.TheName,
                "sendInvoiceReminder",
                SendInvoiceStatementTool.TheName);

            agent.AddSupportingTools("findParty");
        });
    }
}
