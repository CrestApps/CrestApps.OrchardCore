using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Invoicing.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing;

/// <summary>
/// Adds the Invoicing Agent while the Invoicing and AI features are on: invoices, credit notes and statements. The
/// statement tools join when Invoicing Collections is on; estimates and recurring billing have their own agents.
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
            agent.Description = S["Works with invoices and credit notes: finds and reads invoices, sums what customers owe on open invoices, drafts, changes and deletes draft invoices, issues them, approves or rejects invoices waiting for approval, records payments, voids, writes off or reinstates invoices, drafts revisions, issues credit notes and deletes draft ones, e-mails invoices and reminders, and reads or e-mails customer statements. Hand it any job about invoices, receivables, overdue invoices, credit notes or statements. Estimates go to the Estimates Agent, and recurring plans, usage, unbilled work, deposits and late fees to the Billing Agent. Pass the invoice number, the customer, the lines with amounts and currency, the dates, the e-mail addresses and the reason the user gave."];
            agent.Instructions = """
                You work with the store's invoices and credit notes.
                - Find invoices with findInvoices and read one with getInvoice before you issue, change or chase it; getInvoice shows what you may do with it now.
                - draftInvoice saves a new draft; updateDraftInvoice changes a draft (lines given replace all of them; give a saved line's id to keep it); deleteDraftInvoice removes a draft. An invoice's terms are changed on its page only.
                - issueInvoice numbers an invoice and posts what it totals as owed, or submits it for approval when its total needs approval. decideInvoiceApproval is only for invoices waiting for approval: find them with findInvoices and the status pendingApproval.
                - recordInvoicePayment, voidInvoice and writeOffInvoice each need the previewToken from previewInvoiceAction, and issueCreditNote needs the token from previewCreditNote: preview first, tell what it would do, then run the action with that token. deleteDraftCreditNote removes a draft credit note.
                - reviseInvoice drafts a revision of an open invoice; issuing it, on its page, voids the one it revises. reinstateInvoice makes a written-off invoice owed again.
                - sendInvoiceReminder e-mails an open invoice again with its pay link, or issues and sends a draft when the settings say sending issues it; to, cc and bcc send it elsewhere.
                - getCustomerStatement reads a customer's statement in the chat; sendInvoiceStatement e-mails it to them.
                - Estimates, recurring plans, usage, unbilled charges, deposits and late fees are other agents' work.
                """;

            agent.AddTools(
                "findInvoices",
                GetInvoiceTool.TheName,
                "summarizeReceivables",
                "draftInvoice",
                UpdateDraftInvoiceTool.TheName,
                DeleteDraftInvoiceTool.TheName,
                IssueInvoiceTool.TheName,
                DecideInvoiceApprovalTool.TheName,
                PreviewInvoiceActionTool.TheName,
                RecordInvoicePaymentTool.TheName,
                "sendInvoiceReminder",
                SendInvoiceStatementTool.TheName,
                GetCustomerStatementTool.TheName,
                VoidInvoiceTool.TheName,
                WriteOffInvoiceTool.TheName,
                ReinstateInvoiceTool.TheName,
                ReviseInvoiceTool.TheName,
                PreviewCreditNoteTool.TheName,
                IssueCreditNoteTool.TheName,
                DeleteDraftCreditNoteTool.TheName);
        });
    }
}

/// <summary>
/// Adds the Estimates Agent while Invoicing Estimates and the AI features are on. It takes the estimate tools out of the
/// Invoicing Agent: drafting, changing, sending, recording the customer's answer, revising, canceling, deleting a draft
/// and invoicing an estimate.
/// </summary>
[Feature(InvoicingConstants.Features.Estimates)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class EstimatesAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "estimates-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EstimatesAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EstimatesAgentStartup(IStringLocalizer<EstimatesAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Estimates Agent"];
            agent.Description = S["Works with estimates (quotes): finds and reads them, drafts and changes drafts, sends them to the customer, records the customer's acceptance or decline given outside the site, starts revisions, cancels sent estimates, deletes drafts, and turns an estimate into a draft invoice (all of it, its deposit or a percent of its lines). Hand it any job about estimates, quotes or proposals. Pass the estimate's number or id, the customer, the lines with amounts and currency, the dates, the deposit and the reason or name the user gave."];
            agent.Instructions = """
                You work with the store's estimates (quotes).
                - Find estimates with listRecords and the kind estimate (the text filter matches the number, customer or reference, or a status such as draft or sent), and read one with getRecord before you change it.
                - draftEstimate saves a new draft; updateDraftEstimate changes a draft (lines given replace all of them); deleteDraftEstimate removes a draft. A sent estimate is not edited: reviseEstimate starts a revision as a new draft.
                - sendEstimate numbers the draft and e-mails it to the customer with the link to accept or decline it.
                - When the customer answered outside the site, record it with recordEstimateDecision: accepted with the name of who accepted, or declined with their reason.
                - cancelEstimate withdraws a sent estimate for good, with a reason.
                - convertEstimateToInvoice turns a sent or accepted estimate into a draft invoice: all of it, its deposit, or a percent of its lines. Issuing that invoice is the Invoicing Agent's job.
                """;

            agent.AddTools(
                DraftEstimateTool.TheName,
                UpdateDraftEstimateTool.TheName,
                SendEstimateTool.TheName,
                RecordEstimateDecisionTool.TheName,
                ReviseEstimateTool.TheName,
                CancelEstimateTool.TheName,
                DeleteDraftEstimateTool.TheName,
                ConvertEstimateToInvoiceTool.TheName,
                "listRecords",
                "getRecord");

            agent.AddSupportingTools("findParty");
        });
    }
}

/// <summary>
/// Adds the Billing Agent while the Invoicing and AI features are on. It takes the recurring plan tools out of the
/// Invoicing Agent and adds what bills customers beyond a single invoice: recurring plans, usage meters and usage,
/// unbilled charges and tracked time, deposits and late fees, with the record tools for the billable charge, usage meter,
/// late-fee policy and recurring plan kinds. Tools of features that are off are left out.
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
            agent.DisplayText = S["Billing Agent"];
            agent.Description = S["Works with recurring and usage billing: creates, starts, pauses, resumes, runs, cancels and deletes recurring invoice plans; reads and records usage on usage meters; adds unbilled charges and tracked time to draft invoices; asks for deposits and takes paid ones off; charges late fees; and keeps billable charges, usage meters and late-fee policies. Hand it any job about subscriptions billed by invoice, recurring invoices, metered usage, unbilled work or expenses, deposits or late fees. Pass the plan, meter, invoice or customer, the amounts, dates, quantities, rates and event ids the user gave."];
            agent.Instructions = """
                You bill customers beyond a single invoice.
                - Record kinds, with listRecords, getRecord, saveRecord and deleteRecord: billableItem (charges kept to bill later), usageMeter (what customers use) and lateFeePolicy (how late fees are charged). recurringInvoicePlan is read with listRecords and getRecord, and changed with the plan tools.
                - saveRecurringInvoicePlan adds a draft plan or changes one (lines given replace all of them); activateRecurringPlan starts a draft; pauseOrResumeRecurringPlan pauses or resumes it; runRecurringPlanNow makes the invoices of today's due runs now; cancelRecurringPlan ends it for good; deleteRecurringPlan removes a draft. Say what each run does (draft, issue, e-mail or charge the saved card) before you start, resume or run a plan.
                - getMeterUsage reads a meter's latest usage by customer; recordMeterUsage records usage by hand, once per event id: make a unique event id for each use.
                - addBillableChargesToInvoice and addTimeToInvoice add unbilled work to a draft invoice; called without ids, they list what can be added (charges) or add all of the range (time).
                - requestInvoiceDeposit drafts a deposit invoice for part of a draft invoice; once the deposit is paid, deductInvoiceDeposit takes it off the draft.
                - assessLateFee charges the next late fee due on an overdue invoice now, as an issued debit note.
                - Issuing and sending the invoices themselves is the Invoicing Agent's job.
                """;

            agent.AddTools(
                "saveRecurringInvoicePlan",
                "activateRecurringPlan",
                "pauseOrResumeRecurringPlan",
                "runRecurringPlanNow",
                "cancelRecurringPlan",
                "deleteRecurringPlan",
                "getMeterUsage",
                "recordMeterUsage",
                "addBillableChargesToInvoice",
                "addTimeToInvoice",
                RequestInvoiceDepositTool.TheName,
                DeductInvoiceDepositTool.TheName,
                "assessLateFee",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");

            agent.AddSupportingTools("findParty");
        });
    }
}

/// <summary>
/// Adds the My Billing Agent while the Invoicing and AI features are on: the signed-in customer's own invoices and paying
/// them, their statement and receipts (with Transactions), and the surveys they answered (with Surveys). Every tool acts
/// only for the signed-in person; tools of features that are off are left out.
/// </summary>
[Feature(InvoicingConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyBillingAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "my-billing-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyBillingAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyBillingAgentStartup(IStringLocalizer<MyBillingAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["My Billing Agent"];
            agent.Description = S["Helps signed-in customers with their own bills: lists and reads their invoices and what each still owes, starts paying chosen invoices and gives the checkout link, shows their statement of what they owe and paid, gives the link to pay one of their transactions, reads their payment receipts, and lists the surveys they answered or started. Hand it any question a customer asks about their own invoices, payments, balance, receipts or surveys. Pass the invoice or transaction number the person gave."];
            agent.Instructions = """
                You help the signed-in person with their own bills. Every tool acts only for them: never ask for or use another person's id.
                - listMyInvoices lists their invoices with what each still owes; getMyInvoice reads one.
                - payMyInvoices starts paying the invoices they choose and returns the checkout link; they pay on that page, and nothing is charged before. An invoice paid through its order's checkout has its own link.
                - getMyStatement shows what they owe and paid across their transactions, with the link to pay each one still owed; payMyTransaction gives the link for one.
                - getMyPaymentReceipt reads the receipt of one of their payments.
                - listMySurveyResponses lists the surveys they answered or started, with the link to resume or review each.
                - Give links as they come; never make one up. You can't change an invoice, refund or cancel anything: send them to the business for that.
                """;

            agent.AddTools(
                ListMyInvoicesTool.TheName,
                GetMyInvoiceTool.TheName,
                PayMyInvoicesTool.TheName,
                "getMyStatement",
                "payMyTransaction",
                "getMyPaymentReceipt",
                "listMySurveyResponses");
        });
    }
}
