using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.FollowUps.ViewModels;

/// <summary>
/// The settings card of one kind of follow-up.
/// </summary>
public class FollowUpKindSettingsViewModel
{
    /// <summary>
    /// Gets or sets whether follow-ups of the kind are scheduled and sent.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the schedule as typed, such as <c>2, 5, 10</c>.
    /// </summary>
    public string Schedule { get; set; }

    /// <summary>
    /// Gets or sets the time of day sending starts, as <c>HH:mm</c>; empty for midnight.
    /// </summary>
    public string SendFrom { get; set; }

    /// <summary>
    /// Gets or sets the time of day sending stops, as <c>HH:mm</c>; empty for the end of the day.
    /// </summary>
    public string SendUntil { get; set; }

    /// <summary>
    /// Gets or sets the business hours schedule steps are sent in; empty for none.
    /// </summary>
    public string HoursScheduleId { get; set; }

    /// <summary>
    /// Gets or sets the kind's name.
    /// </summary>
    [BindNever]
    public string KindName { get; set; }

    /// <summary>
    /// Gets or sets what the kind is for.
    /// </summary>
    [BindNever]
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the kind's default schedule, as text.
    /// </summary>
    [BindNever]
    public string DefaultSchedule { get; set; }

    /// <summary>
    /// Gets or sets whether the schedule counts back from a date, such as the end of a trial.
    /// </summary>
    [BindNever]
    public bool BeforeAnchor { get; set; }

    /// <summary>
    /// Gets or sets whether the saved send window is never open, so that no step can go out.
    /// </summary>
    [BindNever]
    public bool NeverOpen { get; set; }

    /// <summary>
    /// Gets or sets whether the steps wait because no feature that is turned on sends them.
    /// </summary>
    [BindNever]
    public bool NothingSends { get; set; }

    /// <summary>
    /// Gets or sets whether a business hours schedule is saved that doesn't apply, because the Business Hours feature is off.
    /// </summary>
    [BindNever]
    public bool BusinessHoursIgnored { get; set; }

    /// <summary>
    /// Gets or sets whether a business hours schedule can be chosen.
    /// </summary>
    [BindNever]
    public bool CanUseBusinessHours { get; set; }
}
