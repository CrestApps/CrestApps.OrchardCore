namespace CrestApps.OrchardCore.Banking.EftOrigination.Models;

/// <summary>
/// What a Canadian file (Payments Canada Standard 005) needs of an originator: the values its bank gave, and where that
/// bank differs from the standard. Kept in the originator's <c>Properties</c>.
/// </summary>
public sealed class Cpa005OriginatorSettings
{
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
    /// Gets or sets the user id at the bank that clears the payments. Empty for the originator's id.
    /// </summary>
    public string DirectClearerUserId { get; set; }

    /// <summary>
    /// Gets or sets the transaction code of payments whose purpose has none of its own.
    /// </summary>
    public string TransactionCode { get; set; } = "450";

    /// <summary>
    /// Gets or sets the number of the first file, for a business that sent files from another system before.
    /// </summary>
    public int FirstFileCreationNumber { get; set; } = 1;

    /// <summary>
    /// Gets or sets a line the bank asks for before the header; empty for none.
    /// </summary>
    public string FirstLine { get; set; }

    /// <summary>
    /// Gets or sets what the bank asks for in the place of the file number of a test file, such as <c>TEST</c>; empty when
    /// it numbers test files like the others.
    /// </summary>
    public string TestFileNumber { get; set; }

    /// <summary>
    /// Gets or sets the most days ahead the bank takes a payment; <see langword="null"/> for the standard's 173.
    /// </summary>
    public int? MaxDaysAhead { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the bank takes credits and debits only in files of their own.
    /// </summary>
    public bool IsOneDirection { get; set; }
}
