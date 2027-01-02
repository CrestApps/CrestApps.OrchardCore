using CrestApps.OrchardCore.ResourcePlanning.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

/// <summary>
/// The working time of a capacity profile, in hours.
/// </summary>
public class CapacityProfileWorkingTimeViewModel
{
    /// <summary>Gets or sets where the working time comes from.</summary>
    public CapacitySourceKind Source { get; set; }

    /// <summary>Gets or sets whether the contract is given by the day (else by the week).</summary>
    public bool ByDay { get; set; } = true;

    /// <summary>Gets or sets the hours of a work day.</summary>
    public decimal? HoursPerDay { get; set; }

    /// <summary>Gets or sets the hours of a week.</summary>
    public decimal? HoursPerWeek { get; set; }

    /// <summary>Gets or sets the work days.</summary>
    public List<DayOfWeek> WorkDays { get; set; } = [];

    /// <summary>Gets or sets the shifts of a shift pattern, with empty rows to add more.</summary>
    public List<CapacityShiftRowViewModel> Shifts { get; set; } = [];

    /// <summary>Gets or sets the person's contracted hours a week from Staff, shown as a hint.</summary>
    [BindNever]
    public decimal? StaffContractedHours { get; set; }
}
