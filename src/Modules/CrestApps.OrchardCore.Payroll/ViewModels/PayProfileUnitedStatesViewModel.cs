using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The United States tax forms card of a pay profile.
/// </summary>
public class PayProfileUnitedStatesViewModel
{
    public string TippedOccupation { get; set; }

    public string SecondTippedOccupation { get; set; }

    public bool ExemptFromFederalOvertime { get; set; }

    public bool FarmWorker { get; set; }

    /// <summary>
    /// Gets or sets the occupations offered.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Occupations { get; set; } = [];
}
