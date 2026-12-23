namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// What became of a request for a bank file.
/// </summary>
public sealed class BankDebitFileResult
{
    /// <summary>
    /// Gets or sets the ACH file, or <see langword="null"/> when none was made.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the file's name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets how many debits are in it.
    /// </summary>
    public int Count { get; set; }

    /// <summary>
    /// Gets or sets their total.
    /// </summary>
    public decimal Total { get; set; }

    /// <summary>
    /// Gets or sets how many debits still wait, such as those above the originator's limit.
    /// </summary>
    public int Waiting { get; set; }

    /// <summary>
    /// Gets or sets how many debits ended because their account or authorization no longer allows them.
    /// </summary>
    public int Ended { get; set; }

    /// <summary>
    /// Gets what a person should know.
    /// </summary>
    public IList<string> Problems { get; } = [];
}
