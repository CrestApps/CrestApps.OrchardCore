namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// One return read from a return file: the entry that came back, why, and the fields of its return addenda (type 99).
/// </summary>
public sealed class AchReturn
{
    /// <summary>
    /// Gets or sets the trace number of the original entry, the one the originator sent.
    /// </summary>
    public string OriginalTraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the return reason code, such as R01 (<see cref="AchReturnCodes"/>).
    /// </summary>
    public string ReturnCode { get; set; }

    /// <summary>
    /// Gets or sets the kind of return, which follows from the code.
    /// </summary>
    public AchReturnKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the date of death of a return for a deceased receiver (R14, R15), or <see langword="null"/>.
    /// </summary>
    public DateOnly? DateOfDeath { get; set; }

    /// <summary>
    /// Gets or sets the eight digits of the bank the original entry went to.
    /// </summary>
    public string OriginalReceivingDfi { get; set; }

    /// <summary>
    /// Gets or sets the free information of the addenda.
    /// </summary>
    public string AddendaInformation { get; set; }

    /// <summary>
    /// Gets or sets the trace number of the return entry, or of the dishonored return the contested one answers.
    /// </summary>
    public string ReturnTraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the return reason code of the return that a dishonored or contested return answers, or
    /// <see langword="null"/> for a plain return. Nacha writes it with its last two digits, so it is read as R and those.
    /// </summary>
    public string OriginalReturnCode { get; set; }

    /// <summary>
    /// Gets or sets the trace number of the dishonored return that a contested return answers, or
    /// <see langword="null"/>.
    /// </summary>
    public string DishonoredReturnTraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the return reason code of the dishonored return that a contested return answers, or
    /// <see langword="null"/>.
    /// </summary>
    public string DishonoredReturnCode { get; set; }

    /// <summary>
    /// Gets or sets the trace number of the addenda record.
    /// </summary>
    public string AddendaTraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the entry detail record the addenda followed, or <see langword="null"/> when the file has none.
    /// </summary>
    public AchEntryDetail Entry { get; set; }
}
