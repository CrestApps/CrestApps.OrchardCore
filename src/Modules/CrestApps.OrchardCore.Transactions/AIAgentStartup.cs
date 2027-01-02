using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Transactions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Transactions;

/// <summary>
/// Adds the Transactions Agent while the Transactions and AI features are on. The payment ledger, customer credit and
/// payment terms tools join when their features are on.
/// </summary>
[Feature(TransactionsConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "transactions-agent";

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
            agent.DisplayText = S["Transactions agent"];
            agent.Description = S["Works with what customers owe the store: finds and reads transactions, records payments received outside the site, adjusts a transaction, pays it with the customer's credit, takes back an entry, cancels transactions and their scheduled charges, sends a transaction's own payment link or reminder, adds internal notes, pauses the reminders of one transaction or invoice, keeps a customer or business account out of reminders and late fees, charges a late fee on an overdue invoice, lists payment attempts, and manages payment terms. An invoice, a payment or a check for an invoice, a reminder of an invoice and what customers owe on invoices belong to the invoicing agent. Hand it any job about transactions, balances that are not an invoice's, late fees, keeping someone out of reminders, or payment terms. Pass the transaction or invoice number, the customer, the amount and currency, how and when it was paid, and the reason the user gave."];
            agent.Instructions = """
                You work with transactions: what customers owe the store and what they paid toward it.
                - Find the transaction with listTransactions and read it with getTransaction before you record a payment, cancel it or send a notice; it shows what can be done with it now.
                - recordTransactionPayment can't be removed afterwards and needs a new idempotency key. Use entireBalance for everything still owed, and creditExcess only when the job says to keep an overpayment as the customer's credit.
                - adjustTransaction, applyTransactionCredit and reverseTransactionEntry each need the token from previewTransactionAction: preview the action first, tell what it would do, then run it with that token.
                - cancelTransaction can't be reopened and refunds nothing; cancelTransactionAutoCharge only stops the scheduled charge, so the owner pays the balance themselves.
                - sendTransactionNotice sends either the invoice with the link that pays it or a payment reminder; send the one the job asks for.
                - For payment terms, use listRecords and getRecord (and saveRecord / deleteRecord) with the kind paymentTerm. The partyCollectionSettings kind is read-only, so change a party's reminders and late fees with setPartyCollectionSettings. setTransactionRemindersPaused pauses the reminders of one transaction only, such as an invoice in dispute. assessLateFee charges the next late fee due on an overdue invoice, by the store's policies (the kind lateFeePolicy). listRecords with no kind lists the kinds.
                """;

            agent.AddTools(
                ListTransactionsTool.TheName,
                GetTransactionTool.TheName,
                PreviewTransactionActionTool.TheName,
                RecordTransactionPaymentTool.TheName,
                AdjustTransactionTool.TheName,
                ApplyTransactionCreditTool.TheName,
                ReverseTransactionEntryTool.TheName,
                CancelTransactionTool.TheName,
                CancelTransactionAutoChargeTool.TheName,
                SendTransactionNoticeTool.TheName,
                AddTransactionNoteTool.TheName,
                SetPartyCollectionSettingsTool.TheName,
                SetTransactionRemindersPausedTool.TheName,
                ListPaymentsTool.TheName,
                "assessLateFee",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");
        });
    }
}
