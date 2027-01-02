namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// What one run of a recurring plan would bill.
/// </summary>
/// <param name="Occurrence">The day of the run.</param>
/// <param name="Invoice">
/// The invoice it would make, with its lines, totals and the customer's details filled in, or <see langword="null"/> when it
/// would make none. It is not stored.
/// </param>
/// <param name="NeedsApproval">Whether the invoice would wait for an approver instead of being issued.</param>
/// <param name="Message">Why it would make no invoice, or <see langword="null"/>.</param>
public sealed record RecurringPlanRunPreview(DateOnly Occurrence, Invoice Invoice, bool NeedsApproval, string Message);
