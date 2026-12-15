namespace CrestApps.OrchardCore.Staff.Models;

/// <summary>
/// The optional parts of the staff editor that modules turn on because they read them. A field nobody reads stays out
/// of the way: a small shop sees the person, their employment and their pay, and Workforce or Dispatch bring the fields
/// they schedule and route with. Turn one on with <c>services.Configure&lt;StaffEditorOptions&gt;(...)</c> in the
/// module's startup. A record that already holds a value shows the field anyway, so nothing saved is hidden.
/// </summary>
public sealed class StaffEditorOptions
{
    /// <summary>
    /// Gets or sets whether the Place of Work card (work location, home base and time zone) always shows, such as when
    /// Dispatch routes field workers from their home base. Otherwise the Staff setting decides.
    /// </summary>
    public bool ShowPlaceOfWork { get; set; }

    /// <summary>
    /// Gets or sets whether the employment fields that scheduling reads (seniority date and contracted hours a week)
    /// show, such as when Workforce builds schedules and ranks shift claims by seniority.
    /// </summary>
    public bool ShowSchedulingFields { get; set; }

    /// <summary>
    /// Gets or sets whether an hourly rate can be set for one kind of work (such as a Workforce activity code) next to
    /// the general rate, such as when Workforce costs time by activity.
    /// </summary>
    public bool ShowRatesByKindOfWork { get; set; }
}
