using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// What keeps the invoice tools from an action, decided in one place for the tool and for the sentence of its approval card.
/// </summary>
internal static class InvoiceActionRules
{
    /// <summary>
    /// Finds what keeps an invoice from being issued, or approved, from a chat.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <returns>The problem.</returns>
    public static InvoiceActionProblem ForIssue(Invoice invoice)
        => invoice.AutoCharge
            ? InvoiceActionProblem.ChargesWhenIssued
            : string.IsNullOrEmpty(invoice.RevisionOfId)
                ? InvoiceActionProblem.None
                : InvoiceActionProblem.RevisesAnother;

    /// <summary>
    /// Finds what keeps an open invoice from being voided.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <returns>The problem.</returns>
    public static InvoiceActionProblem ForVoid(Invoice invoice)
        => invoice.AmountPaid > 0m
            ? InvoiceActionProblem.Paid
            : invoice.AmountCredited > 0m
                ? InvoiceActionProblem.Credited
                : InvoiceActionProblem.None;

    /// <summary>
    /// Finds what keeps an open invoice from being written off.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <returns>The problem.</returns>
    public static InvoiceActionProblem ForWriteOff(Invoice invoice)
        => string.IsNullOrEmpty(invoice.InstallmentPlanId)
            ? InvoiceActionProblem.None
            : InvoiceActionProblem.HasSchedule;

    /// <summary>
    /// Finds what keeps a payment from being recorded on an open invoice.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <returns>The problem.</returns>
    public static InvoiceActionProblem ForPayment(Invoice invoice)
        => invoice.Schedule is { Count: > 0 } || !string.IsNullOrEmpty(invoice.InstallmentPlanId)
            ? InvoiceActionProblem.HasSchedule
            : InvoiceActionProblem.None;
}
