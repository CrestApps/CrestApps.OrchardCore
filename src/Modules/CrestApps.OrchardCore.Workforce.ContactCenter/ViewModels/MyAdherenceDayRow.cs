using CrestApps.OrchardCore.Workforce.ContactCenter.Models;

namespace CrestApps.OrchardCore.Workforce.ContactCenter.ViewModels;

/// <summary>
/// A row of the My Work list of adherence days: one saved day of the worker.
/// </summary>
public sealed class MyAdherenceDayRow
{
    /// <summary>
    /// Gets or sets the saved day.
    /// </summary>
    public AdherenceDay Day { get; set; }
}
