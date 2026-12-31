namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// That a person reported a hire to the state by hand. It is kept on the pay profile.
/// </summary>
public sealed class NewHireReport
{
    /// <summary>
    /// The most characters of a confirmation number.
    /// </summary>
    public const int LongestReference = 100;

    /// <summary>
    /// Gets or sets the hire reported, by its day.
    /// </summary>
    public DateOnly HiredOn { get; set; }

    /// <summary>
    /// Gets or sets the day it was reported.
    /// </summary>
    public DateOnly ReportedOn { get; set; }

    /// <summary>
    /// Gets or sets the state's confirmation number, or <see langword="null"/>.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets the user who marked it.
    /// </summary>
    public string ReportedBy { get; set; }

    /// <summary>
    /// Gets or sets when it was marked.
    /// </summary>
    public DateTime? MarkedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the mark was taken back or replaced, or <see langword="null"/> while it stands. A mark is never
    /// erased: who made it, and with which number, stays on the pay profile.
    /// </summary>
    public DateTime? RemovedUtc { get; set; }

    /// <summary>
    /// Gets or sets the user who took the mark back or replaced it.
    /// </summary>
    public string RemovedBy { get; set; }
}
