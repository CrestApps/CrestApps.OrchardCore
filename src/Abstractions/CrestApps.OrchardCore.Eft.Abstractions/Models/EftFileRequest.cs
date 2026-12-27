namespace CrestApps.OrchardCore.Eft.Models;

/// <summary>
/// What a file holds.
/// </summary>
public sealed class EftFileRequest
{
    /// <summary>
    /// Gets or sets the originator's id the bank gave.
    /// </summary>
    public string OriginatorId { get; set; }

    /// <summary>
    /// Gets or sets the five digits of the data centre that receives the file, which the bank gave.
    /// </summary>
    public string DestinationDataCentre { get; set; }

    /// <summary>
    /// Gets or sets the number of the file, 1 to 9999. The bank refuses a number it just had.
    /// </summary>
    public int FileCreationNumber { get; set; }

    /// <summary>
    /// Gets or sets the day the file is made.
    /// </summary>
    public DateOnly CreationDate { get; set; }

    /// <summary>
    /// Gets or sets the currency: CAD, or USD where the bank agreed to it.
    /// </summary>
    public string Currency { get; set; } = "CAD";

    /// <summary>
    /// Gets or sets the originator's short name, which the payee's statement shows.
    /// </summary>
    public string ShortName { get; set; }

    /// <summary>
    /// Gets or sets the originator's full name.
    /// </summary>
    public string LongName { get; set; }

    /// <summary>
    /// Gets or sets the originator's user id at the bank that clears its payments, when that bank asks for it.
    /// </summary>
    public string DirectClearerUserId { get; set; }

    /// <summary>
    /// Gets or sets the bank and branch returned payments go to.
    /// </summary>
    public string ReturnInstitutionNumber { get; set; }

    /// <summary>
    /// Gets or sets the account returned payments go to.
    /// </summary>
    public string ReturnAccountNumber { get; set; }

    /// <summary>
    /// Gets or sets the payments.
    /// </summary>
    public IList<EftPayment> Payments { get; set; } = [];
}
