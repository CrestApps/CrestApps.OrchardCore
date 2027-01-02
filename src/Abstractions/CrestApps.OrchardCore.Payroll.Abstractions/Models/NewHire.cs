namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A person an employer hired, or hired again after they were gone for at least 60 days: someone to report to a state's
/// directory of new hires.
/// </summary>
public sealed class NewHire
{
    /// <summary>
    /// Gets or sets the person's pay profile with the employer.
    /// </summary>
    public EmployeePayProfile Profile { get; set; }

    /// <summary>
    /// Gets or sets the person's name: the legal one of the pay profile, else the staff member's.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the day the person was hired, or hired again.
    /// </summary>
    public DateOnly HiredOn { get; set; }

    /// <summary>
    /// Gets or sets the last day of the employment before, for a person hired again, or <see langword="null"/>.
    /// </summary>
    public DateOnly? LeftOn { get; set; }

    /// <summary>
    /// Gets or sets the state the person works in, such as US-CA, or <see langword="null"/> when nothing says it.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the last day to report the hire, or <see langword="null"/> when the state's rule isn't known here.
    /// </summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>
    /// Gets or sets the report a person marked, or <see langword="null"/> when the hire still has to be reported.
    /// </summary>
    public NewHireReport Report { get; set; }
}
