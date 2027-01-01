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
    /// Gets a value indicating whether the page sends corrections of copies that were filed.
    /// </summary>
    public bool IsCorrection
        => !string.IsNullOrEmpty(Filing?.AmendsId);

    /// <summary>
    /// Gets or sets the people on the copies.
    /// </summary>
    public IReadOnlyList<TaxBanditsStateCopiesPerson> People { get; set; } = [];
}
