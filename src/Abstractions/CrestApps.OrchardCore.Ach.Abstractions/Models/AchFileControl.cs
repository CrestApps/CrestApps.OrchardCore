namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The file control record (type 9): the counts, the entry hash and the totals of the whole file.
/// </summary>
public sealed class AchFileControl
{
    /// <summary>
    /// Gets or sets the number of batches.
    /// </summary>
    public int BatchCount { get; set; }

    /// <summary>
    /// Gets or sets the number of blocks of ten records, the lines of nines included.
    /// </summary>
    public int BlockCount { get; set; }

    /// <summary>
    /// Gets or sets the number of entry and addenda records.
    /// </summary>
    public int EntryAddendaCount { get; set; }

    /// <summary>
    /// Gets or sets the entry hash: the sum of the batches' entry hashes, its last ten digits.
    /// </summary>
    public long EntryHash { get; set; }

    /// <summary>
    /// Gets or sets the total of the debits, in cents.
    /// </summary>
    public long TotalDebitCents { get; set; }

    /// <summary>
    /// Gets or sets the total of the credits, in cents.
    /// </summary>
    public long TotalCreditCents { get; set; }
}
