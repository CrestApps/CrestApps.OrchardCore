namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Something a person did to one of payroll's tax records. It never holds an amount or a tax id.
/// </summary>
public sealed class PayrollActivity
{
    /// <summary>Gets or sets what was done.</summary>
    public PayrollActivityKind Kind { get; set; }

    /// <summary>Gets or sets the id of the record it was done to.</summary>
    public string RecordId { get; set; }

    /// <summary>Gets or sets the employer, or <see langword="null"/> for the whole site.</summary>
    public string EmployerId { get; set; }

    /// <summary>Gets or sets the staff member the record is about, or <see langword="null"/>.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets what exactly changed, such as a form and its box.</summary>
    public string Detail { get; set; }

    /// <summary>Gets or sets why, when the person gave a reason.</summary>
    public string Reason { get; set; }

    /// <summary>Gets or sets the user name of who did it, or <see langword="null"/> for the system.</summary>
    public string Actor { get; set; }

    /// <summary>Gets or sets the user id of who did it, or <see langword="null"/>.</summary>
    public string ActorId { get; set; }
}
