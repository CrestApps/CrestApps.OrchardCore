namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// What a person's capacity is worked out from, in their own time zone: one source of working time (a contract by the
/// day or the week, or shifts), and what takes time away (holidays, time off, absences). Capacity sources fill it
/// (<see cref="Services.ICapacityInputSource"/>) and the capacity calculator reads it.
/// </summary>
public sealed class CapacityInput
{
    /// <summary>
    /// Gets or sets the person's IANA time zone; days are their local dates.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets the contracted minutes of each work day, or <see langword="null"/>.
    /// </summary>
    public int? ContractMinutesPerDay { get; set; }

    /// <summary>
    /// Gets or sets the contracted minutes of a week, split over the work days, or <see langword="null"/>.
    /// </summary>
    public int? ContractMinutesPerWeek { get; set; }

    /// <summary>
    /// Gets or sets the days of the week a contract works.
    /// </summary>
    public List<DayOfWeek> WorkDays { get; set; } = [];

    /// <summary>
    /// Gets or sets the shifts that repeat every week.
    /// </summary>
    public List<CapacityShiftPattern> ShiftPatterns { get; set; } = [];

    /// <summary>
    /// Gets or sets the shifts on given dates, such as published Workforce shifts.
    /// </summary>
    public List<CapacityShift> Shifts { get; set; } = [];

    /// <summary>
    /// Gets or sets the company's non-working days.
    /// </summary>
    public HashSet<DateOnly> Holidays { get; set; } = [];

    /// <summary>
    /// Gets or sets the absences: whole days, minutes of a day, or a time span.
    /// </summary>
    public List<CapacityAbsence> Absences { get; set; } = [];

    /// <summary>
    /// Gets or sets the approved time off, as whole days.
    /// </summary>
    public List<CapacityDateRange> TimeOff { get; set; } = [];

    /// <summary>
    /// Gets whether the input names a contract.
    /// </summary>
    public bool HasContract => ContractMinutesPerDay.HasValue || ContractMinutesPerWeek.HasValue;

    /// <summary>
    /// Gets whether the input names shifts.
    /// </summary>
    public bool HasShifts => ShiftPatterns.Count > 0 || Shifts.Count > 0;
}
