using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Invoicing.AI.Calls;

/// <summary>
/// Describes the call that issues a credit note.
/// </summary>
internal sealed class CreditNoteCallDescriber : IAIToolCallDescriber
{
    private readonly ICreditNoteStore _creditNotes;
    private readonly IInvoiceManager _invoices;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreditNoteCallDescriber"/> class.
    /// </summary>
    /// <param name="creditNotes">The credit notes.</param>
    /// <param name="invoices">The invoices.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CreditNoteCallDescriber(
        ICreditNoteStore creditNotes,
        IInvoiceManager invoices,
        IStringLocalizer<CreditNoteCallDescriber> stringLocalizer)
    {
        _creditNotes = creditNotes;
        _invoices = invoices;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var id = AIModuleTools.ReadString(arguments, "creditNoteId");
        var draft = id is null ? null : await _creditNotes.FindByIdAsync(id, cancellationToken);

        if (draft is null)
        {
            return S["This will be refused: no credit note has the id '{0}'.", id];
        }

        if (draft.Status != CreditNoteStatus.Draft)
        {
            return S["This will be refused: credit note {0} was issued already.", draft.Number];
        }

        var total = draft.Totals?.Total ?? 0m;
        var totalText = AIToolCallText.Money(total, draft.Currency);

        if (!AIModuleTools.TryReadDecimal(arguments, "total", out var given) ||
            given != total ||
            !string.Equals(AIModuleTools.ReadString(arguments, "currency"), draft.Currency, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(AIModuleTools.ReadString(arguments, "disposition"), draft.Disposition.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return S["This will be refused: the draft credit note on invoice {0} is for {1}, and the call says something else.", draft.InvoiceNumber, totalText];
        }

        var invoice = string.IsNullOrEmpty(draft.InvoiceId) ? null : await _invoices.FindByIdAsync(draft.InvoiceId, cancellationToken);
        var number = invoice?.Number ?? draft.InvoiceNumber;
        var customer = InvoiceCallText.Customer(invoice?.BillTo);

        return draft.Disposition switch
        {
            CreditNoteDisposition.Refund => S["Issue a credit note of {0} on invoice {1} and refund {2} to {3} through the payment provider. This can't be undone.", totalText, number, AIToolCallText.Money(CreditNoteRules.GetAmountToGive(draft), draft.Currency), customer],
            CreditNoteDisposition.ReduceBalance => S["Issue a credit note of {0} on invoice {1}: {2} owes that much less. This can't be undone.", totalText, number, customer],
            CreditNoteDisposition.CustomerCredit => S["Issue a credit note of {0} on invoice {1} and keep it as credit of {2} for a later invoice. This can't be undone.", totalText, number, customer],
            _ => S["Issue {0} a credit note of {1} on invoice {2}. This can't be undone.", customer, totalText, number],
        };
    }
}
