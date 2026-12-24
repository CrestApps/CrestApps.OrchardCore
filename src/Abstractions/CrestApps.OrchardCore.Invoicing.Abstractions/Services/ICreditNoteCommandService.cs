namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Credits an issued invoice: drafts a credit note from what is still creditable on it, and issues the credit note, which
/// numbers it and lowers what is owed, refunds, or keeps the amount as the customer's credit, as its disposition says.
/// Each command takes the invoice's lock. The service checks no permission; the caller does.
/// </summary>
public interface ICreditNoteCommandService
{
    /// <summary>
    /// Drafts a credit note for an issued invoice, with each line still creditable on it.
    /// </summary>
    /// <param name="invoiceId">The invoice.</param>
    /// <param name="cancellationToken">A token to cancel the command.</param>
    Task<CreditNoteCommandResult> CreateDraftAsync(string invoiceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Drafts a credit note for part of an issued invoice: an amount of each line named, before tax (or with tax when the
    /// invoice's prices include it), at that line's own taxes, never more than what is left to credit on it. The draft is
    /// written together with what the caller saved in the same session. When the invoice has a draft credit note already,
    /// nothing is written and that one is returned with <see cref="CreditNoteCommandResult.AlreadyDone"/>.
    /// </summary>
    /// <param name="invoiceId">The invoice.</param>
    /// <param name="amounts">The amount to credit of each invoice line, by the line's id.</param>
    /// <param name="reason">Why it is credited, printed on the credit note.</param>
    /// <param name="creditNoteId">A new id to give the credit note, so the caller can write it down in the same transaction, or
    /// <see langword="null"/> to have one made.</param>
    /// <param name="cancellationToken">A token to cancel the command.</param>
    Task<CreditNoteCommandResult> CreateDraftAsync(string invoiceId, IReadOnlyDictionary<string, decimal> amounts, string reason, string creditNoteId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Issues a draft credit note. Repeating it once issued returns it with <see cref="CreditNoteCommandResult.AlreadyDone"/>.
    /// </summary>
    /// <param name="creditNoteId">The credit note.</param>
    /// <param name="cancellationToken">A token to cancel the command.</param>
    Task<CreditNoteCommandResult> IssueAsync(string creditNoteId, CancellationToken cancellationToken = default);
}
