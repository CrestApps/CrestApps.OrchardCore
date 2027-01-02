using CrestApps.OrchardCore.ResourcePlanning.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

/// <summary>
/// The hours an allocation books.
/// </summary>
public class AllocationHoursViewModel
{
    /// <summary>Gets or sets the first date.</summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>Gets or sets the last date.</summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>Gets or sets whether hours are booked for each working day (else in all).</summary>
    public bool ByDay { get; set; } = true;

    /// <summary>Gets or sets the hours of each working day.</summary>
    public decimal? HoursPerDay { get; set; }

    /// <summary>Gets or sets the hours in all.</summary>
    public decimal? TotalHours { get; set; }

    /// <summary>Gets or sets how firmly the hours are booked.</summary>
    public AllocationKind Kind { get; set; }

    /// <summary>Gets or sets why confirmed hours may take the person over capacity.</summary>
    public string OverrideReason { get; set; }

    /// <summary>Gets or sets whether the user may book over capacity.</summary>
    [BindNever]
    public bool CanOverride { get; set; }
}
