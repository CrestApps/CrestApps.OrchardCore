namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// A provider's answer to a submission.
/// </summary>
public sealed class BankDebitSubmitResult
{
    /// <summary>
    /// Gets or sets the bank file or batch the debits are in.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets its name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets the trace number of each debit's current presentment, by its owner id.
    /// </summary>
    public IReadOnlyDictionary<string, string> TraceNumbers { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets why nothing was submitted.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether every debit was taken.
    /// </summary>
    public bool Succeeded
        => !string.IsNullOrEmpty(FileId) && Errors.Count == 0;
}
