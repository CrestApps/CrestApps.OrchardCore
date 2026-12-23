namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The batch control record (type 8): the counts, the entry hash and the totals of one batch.
/// </summary>
public sealed class AchBatchControl
{
    /// <summary>
    /// Gets or sets the service class code, the same as the batch header's.
    /// </summary>
    public string ServiceClassCode { get; set; }

    /// <summary>
    /// Gets or sets the number of entry and addenda records.
    /// </summary>
    public int EntryAddendaCount { get; set; }

    /// <summary>
    /// Gets or sets the entry hash: the sum of the first eight digits of each entry's routing number, its last ten
    /// digits.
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

    /// <summary>
    /// Gets or sets the company identification, the same as the batch header's.
    /// </summary>
    public string CompanyIdentification { get; set; }

    /// <summary>
    /// Gets or sets the message authentication code; usually empty.
    /// </summary>
    public string MessageAuthenticationCode { get; set; }

    /// <summary>
    /// Gets or sets the eight digits of the originating bank.
    /// </summary>
    public string OriginatingDfi { get; set; }

    /// <summary>
    /// Gets or sets the number of the batch, the same as the batch header's.
    /// </summary>
    public int BatchNumber { get; set; }
}
