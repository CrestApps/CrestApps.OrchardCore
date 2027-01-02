namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Why a record has its outcome: a code the importer names and the values its sentence needs. The sentence is made when
/// it is shown, in the reader's language, by the importer's <see cref="IImportLedgerText"/>.
/// </summary>
/// <param name="Code">The code, such as <c>DuplicateEmail</c>. Totals are grouped by it.</param>
/// <param name="Values">The values of the sentence. A value that is about a person needs the person's id on the
/// entry (<see cref="ImportLedgerEntry.PersonId"/>), so it is emptied when they ask to be forgotten.</param>
public sealed record ImportReason(string Code, params string[] Values)
{
    /// <summary>
    /// The longest <see cref="Code"/> that can be stored.
    /// </summary>
    public const int MaxCodeLength = 64;
}
