using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// The site's own stricter values.
/// </summary>
public class OutboundRulesSettingsViewModel
{
    /// <summary>
    /// Gets or sets the schedule calls and texts keep to, besides the hours of the law.
    /// </summary>
    public string CallingScheduleId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the schedule counts at the person's place.
    /// </summary>
    public bool CallingScheduleAtPersonsPlace { get; set; }

    /// <summary>
    /// Gets or sets how many contacts a person gets at most.
    /// </summary>
    public int? MaximumAttempts { get; set; }

    /// <summary>
    /// Gets or sets in how many hours.
    /// </summary>
    public int? AttemptWindowHours { get; set; }

    /// <summary>
    /// Gets or sets the largest share of answered calls that may reach nobody.
    /// </summary>
    public double? MaximumAbandonmentPercent { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a stop counts for calls and texts alike.
    /// </summary>
    public bool StopAppliesToEveryChannel { get; set; }

    /// <summary>
    /// Gets or sets for how many days a callback counts as asked for.
    /// </summary>
    public int? CallbackRequestDays { get; set; }

    /// <summary>
    /// Gets or sets how many days old the copy of a registry may be.
    /// </summary>
    public int? RegistryCopyDays { get; set; }

    /// <summary>
    /// Gets or sets the verified numbers, one on each line.
    /// </summary>
    public string VerifiedCallerIds { get; set; }

    /// <summary>
    /// Gets or sets the schedules to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Schedules { get; set; } = [];
}
