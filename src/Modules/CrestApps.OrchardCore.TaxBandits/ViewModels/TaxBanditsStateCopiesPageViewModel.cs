using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.TaxBandits.ViewModels;

/// <summary>
/// The page of one state's copies.
/// </summary>
public class TaxBanditsStateCopiesPageViewModel
{
    /// <summary>
    /// Gets or sets the filing with the Forms W-2.
    /// </summary>
    public PayrollFiling Filing { get; set; }

    /// <summary>
    /// Gets or sets the state's two letters.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets the employer's name.
    /// </summary>
    public string EmployerName { get; set; }

    /// <summary>
    /// Gets or sets what e-filing calls the copies.
    /// </summary>
    public string TargetType { get; set; }

    /// <summary>
    /// Gets or sets each person's name with the state's wages and income tax.
    /// </summary>
    public IReadOnlyList<(string Name, decimal Wages, decimal Tax)> People { get; set; } = [];
}
