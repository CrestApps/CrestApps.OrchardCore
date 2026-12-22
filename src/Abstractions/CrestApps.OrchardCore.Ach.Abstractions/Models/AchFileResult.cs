namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// A written Nacha file: its text, its records and the trace number each entry got.
/// </summary>
public sealed class AchFileResult
{
    /// <summary>
    /// Gets or sets the file: 94-character records, each followed by <see cref="AchFormat.LineBreak"/>, filled to a
    /// block of ten.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the records of the file.
    /// </summary>
    public AchFile File { get; set; }

    /// <summary>
    /// Gets or sets the trace number of each entry, by its key.
    /// </summary>
    public Dictionary<string, string> TraceNumbers { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the total of the credits, offset entries included, in cents.
    /// </summary>
    public long TotalCreditCents { get; set; }

    /// <summary>
    /// Gets or sets the total of the debits, offset entries included, in cents.
    /// </summary>
    public long TotalDebitCents { get; set; }
}
