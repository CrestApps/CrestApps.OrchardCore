namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// The kinds of files an agency publishes a layout for.
/// </summary>
public enum PayrollFileLayoutFormat
{
    /// <summary>A state's yearly W-2 file.</summary>
    StateW2,

    /// <summary>A state's quarterly wage file.</summary>
    StateWages,

    /// <summary>The Internal Revenue Service's upload of Forms 1099-NEC.</summary>
    ContractorForms,
}
