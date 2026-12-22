namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// What importing a file of returns and notices of change did.
/// </summary>
public sealed class AchReturnImportResult
{
    /// <summary>
    /// Gets or sets a value indicating whether the file was read to its end and what it changed is saved. When it is not,
    /// nothing was recorded, and the file must be imported again.
    /// </summary>
    public bool Completed { get; set; }

    /// <summary>
    /// Gets or sets how many returns closed their payment.
    /// </summary>
    public int Returned { get; set; }

    /// <summary>
    /// Gets or sets how many notices of change corrected their bank account.
    /// </summary>
    public int Corrected { get; set; }

    /// <summary>
    /// Gets or sets how many notices of change wait to be applied.
    /// </summary>
    public int Pending { get; set; }

    /// <summary>
    /// Gets or sets how many returns and notices need a person.
    /// </summary>
    public int NeedsReview { get; set; }

    /// <summary>
    /// Gets or sets how many returns and notices match no entry the site sent.
    /// </summary>
    public int Unmatched { get; set; }

    /// <summary>
    /// Gets or sets how many returns and notices were imported before and changed nothing.
    /// </summary>
    public int AlreadyImported { get; set; }

    /// <summary>
    /// Gets or sets what could not be read or applied, and why. It never holds an account number.
    /// </summary>
    public List<string> Problems { get; set; } = [];

    /// <summary>
    /// Gets or sets the returns and notices that were recorded.
    /// </summary>
    public List<AchReturnItem> Items { get; set; } = [];
}
