using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// Where a person's working time comes from.
/// </summary>
public enum CapacitySourceKind
{
    /// <summary>Their published Workforce shifts when they have any in the period, else their contract.</summary>
    Automatic,

    /// <summary>Their contract: minutes per work day, or minutes per week over the work days.</summary>
    Contract,

    /// <summary>The weekly shift pattern of the profile.</summary>
    ShiftPattern,

    /// <summary>Their published Workforce shifts only.</summary>
    WorkforceShifts,
}

/// <summary>
/// How much a person can work (plan M12 E <c>CapacityProfile</c>): their contract or shift pattern, the holidays they
/// keep and their utilization target. A person without a profile works their Staff contract
/// (<c>ContractedHoursPerWeek</c>) or the site's default day, and keeps the site's holidays.
/// </summary>
public sealed class CapacityProfile : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the staff member; a person has at most one profile.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets where the person's working time comes from.
    /// </summary>
    public CapacitySourceKind Source { get; set; }

    /// <summary>
    /// Gets or sets the minutes of each work day of a contract, or <see langword="null"/>.
    /// </summary>
    public int? MinutesPerDay { get; set; }

    /// <summary>
    /// Gets or sets the minutes of a week of a contract, split over the work days, or <see langword="null"/>.
    /// </summary>
    public int? WeeklyMinutes { get; set; }

    /// <summary>
    /// Gets or sets the days of the week a contract works.
    /// </summary>
    public List<DayOfWeek> WorkDays { get; set; } = [];

    /// <summary>
    /// Gets or sets the shifts of a shift pattern, in the person's local times.
    /// </summary>
    public List<CapacityShiftPattern> Shifts { get; set; } = [];

    /// <summary>
    /// Gets or sets the Business Hours schedule whose closed dates are the person's holidays, or
    /// <see langword="null"/> for the site's.
    /// </summary>
    public string HolidayScheduleId { get; set; }

    /// <summary>
    /// Gets or sets the share of capacity the person should spend on planned work, in percent, or
    /// <see langword="null"/> for the site's.
    /// </summary>
    public int? UtilizationTargetPercent { get; set; }

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}

/// <summary>
/// The site's defaults for resource planning, under Settings.
/// </summary>
public sealed class ResourcePlanningSettings
{
    /// <summary>
    /// Gets or sets the minutes of a work day of a person with neither a profile nor a Staff contract.
    /// </summary>
    public int DefaultMinutesPerDay { get; set; } = 480;

    /// <summary>
    /// Gets or sets the chosen work days of a person whose profile names none; empty means Monday to Friday. Read them
    /// with <see cref="GetDefaultWorkDays"/>.
    /// </summary>
    /// <remarks>
    /// It starts empty because stored days are added to the ones a new object starts with.
    /// </remarks>
    public List<DayOfWeek> DefaultWorkDays { get; set; } = [];

    /// <summary>
    /// Gets or sets the Business Hours schedule whose closed dates are everybody's holidays, or <see langword="null"/>.
    /// </summary>
    public string HolidayScheduleId { get; set; }

    /// <summary>
    /// Gets or sets the utilization target of a person whose profile names none, in percent.
    /// </summary>
    public int DefaultUtilizationTargetPercent { get; set; } = 80;

    /// <summary>
    /// Returns the work days of a person whose profile names none.
    /// </summary>
    /// <returns>The chosen days, or Monday to Friday when none are chosen.</returns>
    public IReadOnlyList<DayOfWeek> GetDefaultWorkDays()
        => DefaultWorkDays is { Count: > 0 } days
            ? days
            : [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
}
