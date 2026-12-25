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

/// <summary>
/// A shift that repeats on days of the week, in local wall times. One whose end is not after its start ends the next day.
/// </summary>
public sealed class CapacityShiftPattern
{
    /// <summary>
    /// Gets or sets the days it starts on.
    /// </summary>
    public List<DayOfWeek> Days { get; set; } = [];

    /// <summary>
    /// Gets or sets the local start.
    /// </summary>
    public TimeOnly Start { get; set; }

    /// <summary>
    /// Gets or sets the local end.
    /// </summary>
    public TimeOnly End { get; set; }

    /// <summary>
    /// Gets or sets the unpaid break, in minutes.
    /// </summary>
    public int BreakMinutes { get; set; }
}

/// <summary>
/// A shift on a date: either in local wall times (<see cref="Date"/>, <see cref="Start"/>, <see cref="End"/>) or as
/// UTC instants (<see cref="StartUtc"/>, <see cref="EndUtc"/>). It belongs to the local date it starts on.
/// </summary>
public sealed class CapacityShift
{
    /// <summary>
    /// Gets or sets the local date it starts on, for a shift in wall times.
    /// </summary>
    public DateOnly? Date { get; set; }

    /// <summary>
    /// Gets or sets the local start, for a shift in wall times.
    /// </summary>
    public TimeOnly? Start { get; set; }

    /// <summary>
    /// Gets or sets the local end, for a shift in wall times; one not after the start ends the next day.
    /// </summary>
    public TimeOnly? End { get; set; }

    /// <summary>
    /// Gets or sets the start, for a shift as instants.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the end, for a shift as instants.
    /// </summary>
    public DateTime? EndUtc { get; set; }

    /// <summary>
    /// Gets or sets the unpaid breaks, in minutes.
    /// </summary>
    public int BreakMinutes { get; set; }

    /// <summary>
    /// Makes a shift in local wall times.
    /// </summary>
    /// <param name="date">The date it starts on.</param>
    /// <param name="start">The start.</param>
    /// <param name="end">The end.</param>
    /// <param name="breakMinutes">The unpaid breaks, in minutes.</param>
    /// <returns>The shift.</returns>
    public static CapacityShift Local(DateOnly date, TimeOnly start, TimeOnly end, int breakMinutes = 0)
        => new() { Date = date, Start = start, End = end, BreakMinutes = breakMinutes };

    /// <summary>
    /// Makes a shift between two instants.
    /// </summary>
    /// <param name="startUtc">The start.</param>
    /// <param name="endUtc">The end.</param>
    /// <param name="breakMinutes">The unpaid breaks, in minutes.</param>
    /// <returns>The shift.</returns>
    public static CapacityShift Utc(DateTime startUtc, DateTime endUtc, int breakMinutes = 0)
        => new() { StartUtc = startUtc, EndUtc = endUtc, BreakMinutes = breakMinutes };
}

/// <summary>
/// An absence: a whole day (<see cref="Date"/> alone), some minutes of a day (<see cref="Date"/> and
/// <see cref="Minutes"/>), or a span of time (<see cref="StartUtc"/> and <see cref="EndUtc"/>).
/// </summary>
public sealed class CapacityAbsence
{
    /// <summary>
    /// Gets or sets the local date, for a whole or partial day.
    /// </summary>
    public DateOnly? Date { get; set; }

    /// <summary>
    /// Gets or sets the minutes away on <see cref="Date"/>; <see langword="null"/> is the whole day.
    /// </summary>
    public int? Minutes { get; set; }

    /// <summary>
    /// Gets or sets the start of a timed absence.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the end of a timed absence.
    /// </summary>
    public DateTime? EndUtc { get; set; }

    /// <summary>
    /// Gets whether the absence takes the whole day.
    /// </summary>
    public bool IsWholeDay => Date.HasValue && !Minutes.HasValue;

    /// <summary>
    /// Gets whether the absence is a span of time.
    /// </summary>
    public bool IsTimed => StartUtc.HasValue && EndUtc.HasValue;
}

/// <summary>
/// A range of dates, both included.
/// </summary>
/// <param name="Start">The first date.</param>
/// <param name="End">The last date.</param>
public readonly record struct CapacityDateRange(DateOnly Start, DateOnly End)
{
    /// <summary>
    /// Gets whether a date is in the range.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <returns>Whether it is.</returns>
    public bool Contains(DateOnly date) => date >= Start && date <= End;
}
