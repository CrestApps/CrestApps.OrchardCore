namespace CrestApps.OrchardCore.Banking.EftOrigination.ViewModels;

/// <summary>
/// The editor of what the Canadian format (CPA 005) needs of an originator.
/// </summary>
public class Cpa005OriginatorViewModel
{
    /// <summary>
    /// Gets or sets the originator's id.
    /// </summary>
    public string OriginatorId { get; set; }

    /// <summary>
    /// Gets or sets the data centre that receives the files.
    /// </summary>
    public string DestinationDataCentre { get; set; }

    /// <summary>
    /// Gets or sets the short name.
    /// </summary>
    public string ShortName { get; set; }

    /// <summary>
    /// Gets or sets the full name.
    /// </summary>
    public string LongName { get; set; }

    /// <summary>
    /// Gets or sets the user id at the bank that clears the payments.
    /// </summary>
    public string DirectClearerUserId { get; set; }

    /// <summary>
    /// Gets or sets the transaction code of payments whose purpose has none of its own.
    /// </summary>
    public string TransactionCode { get; set; }

    /// <summary>
    /// Gets or sets the number of the first file.
    /// </summary>
    public int FirstFileCreationNumber { get; set; }

    /// <summary>
    /// Gets or sets the line before the header.
    /// </summary>
    public string FirstLine { get; set; }

    /// <summary>
    /// Gets or sets what stands in the place of the number of a test file.
    /// </summary>
    public string TestFileNumber { get; set; }

    /// <summary>
    /// Gets or sets the most days ahead the bank takes a payment.
    /// </summary>
    public int? MaxDaysAhead { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the bank takes credits and debits only in files of their own.
    /// </summary>
    public bool IsOneDirection { get; set; }
}
