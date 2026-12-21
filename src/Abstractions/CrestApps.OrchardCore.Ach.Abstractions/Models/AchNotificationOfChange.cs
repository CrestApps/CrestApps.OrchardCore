namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// One notification of change read from a return file: the entry the receiving bank asks to correct and the corrected
/// data of its addenda (type 98).
/// </summary>
public sealed class AchNotificationOfChange
{
    /// <summary>
    /// Gets or sets the trace number of the original entry.
    /// </summary>
    public string OriginalTraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the change code, such as C01 (<see cref="AchChangeCodes"/>).
    /// </summary>
    public string ChangeCode { get; set; }

    /// <summary>
    /// Gets or sets the eight digits of the bank the original entry went to.
    /// </summary>
    public string OriginalReceivingDfi { get; set; }

    /// <summary>
    /// Gets or sets the corrected data as the addenda holds it, twenty-nine characters with the trailing spaces trimmed.
    /// </summary>
    public string CorrectedData { get; set; }

    /// <summary>
    /// Gets or sets the corrected data read by its change code, or <see langword="null"/> for a code that is not a
    /// Nacha change code.
    /// </summary>
    public AchChangeCorrection Correction { get; set; }

    /// <summary>
    /// Gets or sets the trace number of the addenda record.
    /// </summary>
    public string AddendaTraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the entry detail record the addenda followed, or <see langword="null"/> when the file has none.
    /// </summary>
    public AchEntryDetail Entry { get; set; }
}
