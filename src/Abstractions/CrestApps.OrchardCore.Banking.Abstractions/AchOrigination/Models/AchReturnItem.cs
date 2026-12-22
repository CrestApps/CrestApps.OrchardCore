using CrestApps.Core.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// One return or notice of change read from a file of the bank. It never holds a full account number in clear text.
/// </summary>
public sealed class AchReturnItem : CatalogItem
{
    /// <summary>
    /// Gets or sets what the bank sent back.
    /// </summary>
    public AchReturnItemKind Kind { get; set; }

    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public AchReturnItemStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the trace number of the entry it is about.
    /// </summary>
    public string TraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the return code or change code, such as R01 or C01.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the trace number the bank gave the return itself.
    /// </summary>
    public string BankTraceNumber { get; set; }

    /// <summary>
    /// Gets or sets what the classifier says to do next, such as Retry or AccountUnusable.
    /// </summary>
    public string Action { get; set; }

    /// <summary>
    /// Gets or sets the bank's own text on the return.
    /// </summary>
    public string Information { get; set; }

    /// <summary>
    /// Gets or sets the corrected data of a notice of change, protected because it can be a full account number.
    /// </summary>
    public ProtectedValue CorrectedData { get; set; }

    /// <summary>
    /// Gets or sets the id of the matching entry, or <see langword="null"/>.
    /// </summary>
    public string EntryId { get; set; }

    /// <summary>
    /// Gets or sets the id of the file the entry was sent in, or <see langword="null"/> when the line does not prove that
    /// the bank processed that file (<see cref="IsAnswer"/>).
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the id of the originator profile, or <see langword="null"/>.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the kind of source whose access rules decide who may see it, or <see langword="null"/>.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the access scope within the source kind, or <see langword="null"/>.
    /// </summary>
    public string AccessScope { get; set; }

    /// <summary>
    /// Gets or sets the kind of record the entry belongs to.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the entry belongs to.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the entry collects money instead of sending it.
    /// </summary>
    public bool IsDebit { get; set; }

    /// <summary>
    /// Gets or sets the entry's amount, in United States dollars.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the name on the entry.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the bank the line names, the first eight digits of its routing number, or <see langword="null"/>.
    /// </summary>
    public string LineBank { get; set; }

    /// <summary>
    /// Gets or sets the amount the line carries, in United States dollars, or <see langword="null"/>.
    /// </summary>
    public decimal? LineAmount { get; set; }

    /// <summary>
    /// Gets or sets the last digits of the account number the line carries, or <see langword="null"/> when the bank left
    /// it out.
    /// </summary>
    public string LineAccountLastFour { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the entry the line sends back collected money, or <see langword="null"/>
    /// when the line does not say.
    /// </summary>
    public bool? LineIsDebit { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the line is about the payment beyond doubt: its bank, amount and account
    /// number are those of the only payment with the trace number, or a person said so. Only such a line proves that the
    /// bank processed the payment's file.
    /// </summary>
    public bool IsAnswer { get; set; }

    /// <summary>
    /// Gets or sets the name of the bank's file it was read from.
    /// </summary>
    public string ImportFileName { get; set; }

    /// <summary>
    /// Gets or sets the hash of the bank's file it was read from, account numbers blanked.
    /// </summary>
    public string ImportHash { get; set; }

    /// <summary>
    /// Gets or sets when it was imported.
    /// </summary>
    public DateTime ReceivedUtc { get; set; }

    /// <summary>
    /// Gets or sets the day a notice of change must be applied by.
    /// </summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>
    /// Gets or sets when it was applied or reviewed.
    /// </summary>
    public DateTime? ClosedUtc { get; set; }

    /// <summary>
    /// Gets or sets who applied or reviewed it.
    /// </summary>
    public string ClosedBy { get; set; }

    /// <summary>
    /// Gets or sets why it needs a person, or what the person noted.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets the payments with its trace number a person said were not returned, by the id of the record each
    /// belongs to (<see cref="AchOriginatedEntry.OwnerId"/>). Until a return is applied, any other payment it can be about
    /// is not recorded as paid, also when the return is reviewed.
    /// </summary>
    public List<string> NotReturned { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether it waits only because the feature its payment belongs to is off, or because
    /// its file is not recorded as sent, so it can be tried again once that changed.
    /// </summary>
    public bool CanRetry { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the site fetched it from the bank itself, through a transport. One that was
    /// imported by hand or by a workflow can be forged.
    /// </summary>
    public bool IsFromBank { get; set; }

    /// <summary>
    /// Gets or sets the status of the bank account after a notice of change corrected it.
    /// </summary>
    public BankAccountStatus? AccountStatus { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the corrected bank account must be checked before money goes to it.
    /// </summary>
    public bool NeedsAccountCheck { get; set; }
}
