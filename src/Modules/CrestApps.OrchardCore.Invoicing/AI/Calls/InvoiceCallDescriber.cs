using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.AI.Calls;

/// <summary>
/// Describes the calls that issue, approve, void, write off, delete, remind of or record a payment on an invoice.
/// </summary>
internal sealed class InvoiceCallDescriber : IAIToolCallDescriber
{
    private readonly IInvoiceManager _invoices;
    private readonly ITransactionManager _transactions;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="InvoiceCallDescriber"/> class.
    /// </summary>
    /// <param name="invoices">The invoices.</param>
    /// <param name="transactions">The ledger, which has what is still owed.</param>
    /// <param name="siteService">The site's settings, which have the amount that needs an approval.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public InvoiceCallDescriber(
        IInvoiceManager invoices,
        ITransactionManager transactions,
        ISiteService siteService,
        IStringLocalizer<InvoiceCallDescriber> stringLocalizer)
    {
        _invoices = invoices;
        _transactions = transactions;
        _siteService = siteService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var key = AIModuleTools.ReadString(arguments, "invoice");

        if (await InvoiceCallText.FindAsync(_invoices, key, cancellationToken) is not { } invoice)
        {
            return S["This will be refused: no invoice has the number or id '{0}'.", key];
        }

        return toolName switch
        {
            IssueInvoiceTool.TheName => await DescribeIssueAsync(arguments, invoice),
            DecideInvoiceApprovalTool.TheName => DescribeDecision(arguments, invoice),
            DeleteDraftInvoiceTool.TheName => DescribeDelete(invoice),
            SendInvoiceReminderTool.ToolName => DescribeReminder(invoice),
            VoidInvoiceTool.TheName or WriteOffInvoiceTool.TheName or RecordInvoicePaymentTool.TheName => await DescribeMoneyAsync(toolName, arguments, invoice, cancellationToken),
            _ => null,
        };
    }

    private async Task<string> DescribeIssueAsync(AIFunctionArguments arguments, Invoice invoice)
    {
        if (invoice.Status != InvoiceStatus.Draft)
        {
            return NotInState(invoice, S["only a draft can be issued"]);
        }

        var customer = InvoiceCallText.Customer(invoice.BillTo);
        var total = TotalOf(invoice);

        if (InvoiceAIToolBase.ReadBool(arguments, "submitForApproval") == true)
        {
            return S["Submit the draft invoice for {0} of {1} for approval. Someone else approves it before it is issued.", customer, total];
        }

        if (InvoiceApprovalRules.Requires(invoice, await _siteService.GetSettingsAsync<InvoicingSettings>()))
        {
            return S["This will be refused: the draft invoice for {0} of {1} needs an approval before it is issued.", customer, total];
        }

        if (InvoiceAIToolBase.ReadBool(arguments, "send") != true)
        {
            return S["Issue the draft invoice for {0} of {1}. They owe it from then on. It is not e-mailed.", customer, total];
        }

        return InvoiceCallText.Recipients(invoice.BillTo) is { } recipients
            ? S["Issue the draft invoice for {0} of {1} and e-mail it to {2}. They owe it from then on.", customer, total, recipients]
            : S["Issue the draft invoice for {0} of {1}. They owe it from then on. It can't be e-mailed, because the customer has no e-mail address.", customer, total];
    }

    private string DescribeDecision(AIFunctionArguments arguments, Invoice invoice)
    {
        if (invoice.Status != InvoiceStatus.PendingApproval)
        {
            return NotInState(invoice, S["only an invoice that waits for approval can be approved or rejected"]);
        }

        return AIModuleTools.ReadString(arguments, "decision")?.ToLowerInvariant() switch
        {
            "approve" => S["Approve the invoice for {0} of {1}. That issues it.", InvoiceCallText.Customer(invoice.BillTo), TotalOf(invoice)],
            "reject" => S["Reject the invoice for {0} of {1}. It becomes a draft again.", InvoiceCallText.Customer(invoice.BillTo), TotalOf(invoice)],
            _ => null,
        };
    }

    private string DescribeDelete(Invoice invoice)
        => InvoiceLifecycle.CanDelete(invoice)
            ? S["Delete the draft invoice for {0} of {1}. This can't be undone.", InvoiceCallText.Customer(invoice.BillTo), TotalOf(invoice)]
            : NotInState(invoice, S["only a draft can be deleted"]);

    private string DescribeReminder(Invoice invoice)
    {
        if (invoice.Status != InvoiceStatus.Open || invoice.AmountDue <= 0m)
        {
            return S["This will be refused: nothing is owed on invoice {0} now.", NameOf(invoice)];
        }

        return InvoiceCallText.Recipients(invoice.BillTo) is { } recipients
            ? S["E-mail {0} at {1} a reminder of invoice {2}, which still owes {3}.", InvoiceCallText.Customer(invoice.BillTo), recipients, NameOf(invoice), AIToolCallText.Money(invoice.AmountDue, invoice.Currency)]
            : S["This will be refused: {0} has no e-mail address to send a reminder of invoice {1} to.", InvoiceCallText.Customer(invoice.BillTo), NameOf(invoice)];
    }

    private async Task<string> DescribeMoneyAsync(string toolName, AIFunctionArguments arguments, Invoice invoice, CancellationToken cancellationToken)
    {
        if (invoice.Status != InvoiceStatus.Open)
        {
            return NotInState(invoice, S["only an open invoice can be changed this way"]);
        }

        var transaction = string.IsNullOrEmpty(invoice.TransactionId) ? null : await _transactions.FindByIdAsync(invoice.TransactionId, cancellationToken);
        var owed = transaction?.OutstandingAmount ?? invoice.AmountDue;
        var owedText = AIToolCallText.Money(owed, invoice.Currency);

        // The arguments give the amount as it was previewed. Another one is refused, whatever the chat said.
        if (!AIModuleTools.TryReadDecimal(arguments, "amount", out var amount) ||
            amount is null ||
            !string.Equals(AIModuleTools.ReadString(arguments, "currency"), invoice.Currency, StringComparison.OrdinalIgnoreCase) ||
            (toolName == RecordInvoicePaymentTool.TheName ? amount <= 0m || amount > owed : amount != owed))
        {
            return S["This will be refused: invoice {0} still owes {1}, and the amount given does not fit that.", NameOf(invoice), owedText];
        }

        var customer = InvoiceCallText.Customer(invoice.BillTo);

        return toolName switch
        {
            VoidInvoiceTool.TheName => S["Void invoice {0} of {1}: {2} will no longer be owed. This can't be undone.", NameOf(invoice), customer, owedText],
            WriteOffInvoiceTool.TheName => S["Write off invoice {0} of {1}: the {2} still owed is given up as uncollectible.", NameOf(invoice), customer, owedText],
            _ => S["Record that {0} paid {1} outside the site on invoice {2}, which then still owes {3}.", customer, AIToolCallText.Money(amount.Value, invoice.Currency), NameOf(invoice), AIToolCallText.Money(owed - amount.Value, invoice.Currency)],
        };
    }

    private string NotInState(Invoice invoice, string rule)
        => S["This will be refused: {0}, and the invoice for {1} of {2} is {3}.", rule, InvoiceCallText.Customer(invoice.BillTo), TotalOf(invoice), StatusOf(invoice.Status)];

    private string StatusOf(InvoiceStatus status)
        => status switch
        {
            InvoiceStatus.Draft => S["a draft"],
            InvoiceStatus.PendingApproval => S["waiting for approval"],
            InvoiceStatus.Open => S["issued"],
            InvoiceStatus.Void => S["void"],
            InvoiceStatus.Uncollectible => S["written off"],
            _ => status.ToString(),
        };

    private static string TotalOf(Invoice invoice)
        => AIToolCallText.Money(invoice.Totals?.Total ?? 0m, invoice.Currency);

    private static string NameOf(Invoice invoice)
        => invoice.Number ?? invoice.ItemId;
}
