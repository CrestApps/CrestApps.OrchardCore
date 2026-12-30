namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The United States card of an employer.
/// </summary>
public class EmployerUnitedStatesViewModel
{
    /// <summary>
    /// Gets or sets the years the employer files Form 944, separated by commas.
    /// </summary>
    public string Form944Years { get; set; }

    /// <summary>
    /// Gets or sets the industry code (NAICS).
    /// </summary>
    public string IndustryCode { get; set; }

    /// <summary>
    /// Gets or sets the code of the Texas county most employees work in.
    /// </summary>
    public string TexasCountyCode { get; set; }

    /// <summary>
    /// Gets or sets the number of Texas employees outside that county.
    /// </summary>
    public int? TexasEmployeesOutsideCounty { get; set; }
}
