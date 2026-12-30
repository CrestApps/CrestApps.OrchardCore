namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// That a person reported a hire to the state by hand. It is kept on the pay profile.
/// </summary>
public sealed class NewHireReport
{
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
}
