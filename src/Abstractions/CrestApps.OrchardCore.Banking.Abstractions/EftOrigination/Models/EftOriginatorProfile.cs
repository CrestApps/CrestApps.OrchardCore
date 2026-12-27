using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Models;

/// <summary>
/// How the business appears on the EFT files one of its Canadian accounts sends: the values its bank gave it.
/// </summary>
public sealed class EftOriginatorProfile : CatalogItem, INameAwareModel, IModifiedUtcAwareModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether files are sent with it.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the business's own account the money leaves from. Returned payments go back to it.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the originator's id the bank gave.
    /// </summary>
    public string OriginatorId { get; set; }

    /// <summary>
    /// Gets or sets the five digits of the data centre that receives the files.
    /// </summary>
    public string DestinationDataCentre { get; set; }

    /// <summary>
    /// Gets or sets the short name the payee's statement shows.
    /// </summary>
    public string ShortName { get; set; }

    /// <summary>
    /// Gets or sets the business's full name.
    /// </summary>
    public string LongName { get; set; }

    /// <summary>
    /// Gets or sets the user id at the bank that clears the payments, when it asks for one.
    /// </summary>
    public string DirectClearerUserId { get; set; }

    /// <summary>
    /// Gets or sets the transaction code of payments that are not pay. Pay is always sent as payroll (200).
    /// </summary>
    public string TransactionCode { get; set; } = "450";

    /// <summary>
    /// Gets or sets the number of the first file, for a business that sent files from another system before.
    /// </summary>
    public int FirstFileCreationNumber { get; set; } = 1;

    /// <summary>
    /// Gets or sets the most one file may send, or <see langword="null"/> for no limit.
    /// </summary>
    public decimal? MaxFileCredits { get; set; }

    /// <summary>
    /// Gets or sets when it was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
