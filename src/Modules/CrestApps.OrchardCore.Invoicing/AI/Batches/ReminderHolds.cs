using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.AI.Batches;

/// <summary>
/// Finds why a customer should not be reminded of an invoice now: somebody paused the reminders, or what is owed is covered
/// already. The site's own reminders keep to the same pauses. A person can still send one when they ask for it all the same.
/// </summary>
internal static class ReminderHolds
{
    /// <summary>
    /// The argument that sends a reminder although something speaks against it.
    /// </summary>
    public const string SendAnywayArgument = "sendAnyway";

    /// <summary>
    /// Finds the reason not to remind of an invoice.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="invoice">The open invoice.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The reason, such as <c>the reminders of this customer are paused</c>, or <see langword="null"/>.</returns>
    public static async Task<string> FindAsync(IServiceProvider services, Invoice invoice, CancellationToken cancellationToken)
    {
        if (invoice.RemindersPaused)
        {
            return "the reminders of this invoice are paused";
        }

        var party = invoice.BillTo?.Party ?? default;
        var transaction = !string.IsNullOrEmpty(invoice.TransactionId) && services.GetService<ITransactionManager>() is { } transactions
            ? await transactions.FindByIdAsync(invoice.TransactionId, cancellationToken)
            : null;

        if (transaction is { RemindersPaused: true })
        {
            return "the reminders of this debt are paused";
        }

        if (services.GetService<IPartyCollectionSettingsService>() is { } collections &&
            ((!party.IsEmpty && await collections.GetAsync(party, cancellationToken) is { RemindersPaused: true }) ||
            (transaction is not null && (await collections.GetExclusionsAsync(cancellationToken)).AreRemindersPaused(transaction))))
        {
            return "the reminders of this customer are paused";
        }

        if (await GetCreditAsync(services, invoice, cancellationToken) is var credit && credit >= invoice.AmountDue)
        {
            return $"the customer has a credit of {AIToolCallText.Money(credit, invoice.Currency)}, which covers it: use the credit first";
        }

        if (services.GetService<ICreditNoteStore>() is { } creditNotes &&
            (await creditNotes.ListByInvoiceAsync(invoice.ItemId, cancellationToken))
                .Where(note => note.Status == CreditNoteStatus.Draft && note.Disposition == CreditNoteDisposition.ReduceBalance)
                .Sum(note => note.Totals?.Total ?? 0m) >= invoice.AmountDue)
        {
            return "a credit note for all of it is a draft that is not issued yet";
        }

        return null;
    }

    /// <summary>
    /// Gets the credit the customer of an invoice can use for it.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="invoice">The invoice.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The credit, or zero.</returns>
    public static async Task<decimal> GetCreditAsync(IServiceProvider services, Invoice invoice, CancellationToken cancellationToken)
    {
        var party = invoice.BillTo?.Party ?? default;

        return !party.IsEmpty && services.GetService<ICustomerCreditService>() is { } credits && credits.CanHold(party)
            ? await credits.GetBalanceAsync(party, invoice.Currency, cancellationToken)
            : 0m;
    }
}
