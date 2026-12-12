using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using NodaTime;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;

/// <summary>
/// Works out a person's capacity and demand on each of their local dates (plan M12 D and E), and nothing else: it reads
/// nothing and saves nothing. The rules are the interpretations of the golden capacity fixture
/// (<c>tests/fixtures/psa/resource-planning/README.md</c>):
/// <list type="bullet">
/// <item>Days are the person's local dates. A contract gives fixed minutes on each work day, whatever daylight-saving
/// does; a weekly contract is split over the work days, the remainder a minute at a time to the earliest days of the
/// week.</item>
/// <item>A shift lasts the real time between its local start and end (an hour less or more across a daylight-saving
/// change) less its break, and belongs entirely to the date it starts on. A skipped local time moves forward by the
/// gap; a repeated one is the earlier.</item>
/// <item>A holiday, a whole-day absence or a day of time off sets the date to 0. Timed absences, merged first, take
/// their overlap with the date's shifts (or with a contract day that starts at 09:00); partial absences take their
/// minutes; a date never goes below 0.</item>
/// <item>A working day has scheduled work and is not a holiday; time off and absences don't change that, so demand
/// stays on them and shows as over-allocation. Minutes per day apply on each working day of an allocation; total
/// minutes are spread over the working days of its whole range, the first days taking a minute more.</item>
/// </list>
/// </summary>
public static class CapacityCalculator
{
    private static readonly DayOfWeek[] _week = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    /// <summary>
    /// Works out the capacity and demand of the dates from <paramref name="from"/> to <paramref name="to"/>.
    /// </summary>
    /// <param name="input">The person's working time and what takes it away.</param>
    /// <param name="from">The first date of the view.</param>
    /// <param name="to">The last date of the view.</param>
    /// <param name="demands">The allocations and scheduled work, or <see langword="null"/>.</param>
    /// <param name="demandKinds">The kinds of demand to count, or <see langword="null"/> for both.</param>
    /// <returns>The dates of the view, or why the input was refused.</returns>
    public static CapacityResult Calculate(CapacityInput input, DateOnly from, DateOnly to, IReadOnlyList<CapacityDemand> demands = null, IReadOnlyCollection<AllocationKind> demandKinds = null)
    {
        ArgumentNullException.ThrowIfNull(input);

        demands ??= [];

        if (Validate(input, from, to, demands) is { } error)
        {
            return Failed(error);
        }

        var zone = CalendarTime.GetZone(input.TimeZoneId);
        var spanStart = from.AddDays(-1);
        var spanEnd = to;

        foreach (var demand in demands)
        {
            spanStart = demand.Start < spanStart ? demand.Start : spanStart;
            spanEnd = demand.End > spanEnd ? demand.End : spanEnd;
        }

        var shifts = ResolveShifts(input, zone, spanStart, spanEnd);

        if (shifts.Any(shift => !shift.Valid))
        {
            return Failed(ResourcePlanningConstants.CapacityErrors.InvalidShift);
        }

        if (Overlaps(shifts.Where(shift => shift.Date >= from.AddDays(-1) && shift.Date <= to)))
        {
            return Failed(ResourcePlanningConstants.CapacityErrors.OverlappingShifts);
        }

        var shiftsByDate = shifts.ToLookup(shift => shift.Date);
        var calendar = new WorkCalendar(input, shiftsByDate);
        var cells = new List<CapacityCell>();
        var timed = MergeTimedAbsences(input.Absences);

        for (var date = from; date <= to; date = date.AddDays(1))
        {
            cells.Add(new CapacityCell
            {
                Date = date,
                CapacityMinutes = CapacityOf(input, zone, date, calendar, shiftsByDate, timed),
                IsWorkingDay = calendar.IsWorkingDay(date),
            });
        }

        var byDate = cells.ToDictionary(cell => cell.Date);

        foreach (var demand in demands)
        {
            if (demand.Released || (demandKinds is not null && !demandKinds.Contains(demand.Kind)))
            {
                continue;
            }

            if (Spread(demand, calendar) is not { } parts)
            {
                return Failed(ResourcePlanningConstants.CapacityErrors.NoWorkingDays);
            }

            foreach (var (date, minutes) in parts)
            {
                if (byDate.TryGetValue(date, out var cell))
                {
                    cell.DemandMinutes += minutes;

                    if (demand.Kind == AllocationKind.Hard)
                    {
                        cell.HardDemandMinutes += minutes;
                    }
                }
            }
        }

        return new CapacityResult { Cells = cells };
    }

    /// <summary>
    /// Spreads a demand over its dates: its minutes per day on each working day of its range, or its total minutes over
    /// those days, the first days taking a minute more.
    /// </summary>
    /// <param name="input">The person's working time.</param>
    /// <param name="demand">The demand.</param>
    /// <returns>The minutes of each date, or <see langword="null"/> when total minutes have no working day to go on.</returns>
    public static IReadOnlyList<(DateOnly Date, int Minutes)> Spread(CapacityInput input, CapacityDemand demand)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(demand);

        var zone = CalendarTime.GetZone(input.TimeZoneId);
        var shifts = ResolveShifts(input, zone, demand.Start, demand.End);

        return Spread(demand, new WorkCalendar(input, shifts.ToLookup(shift => shift.Date)));
    }

    private static string Validate(CapacityInput input, DateOnly from, DateOnly to, IReadOnlyList<CapacityDemand> demands)
    {
        var sources = (input.ContractMinutesPerDay.HasValue ? 1 : 0) + (input.ContractMinutesPerWeek.HasValue ? 1 : 0) + (input.HasShifts ? 1 : 0);

        if (sources != 1)
        {
            return ResourcePlanningConstants.CapacityErrors.CapacitySource;
        }

        if (input.ContractMinutesPerDay < 0
            || input.ContractMinutesPerWeek < 0
            || input.Absences.Any(absence => absence.Minutes < 0)
            || input.ShiftPatterns.Any(shift => shift.BreakMinutes < 0)
            || input.Shifts.Any(shift => shift.BreakMinutes < 0))
        {
            return ResourcePlanningConstants.CapacityErrors.NegativeMinutes;
        }

        if (to < from
            || input.TimeOff.Any(range => range.End < range.Start)
            || input.Absences.Any(absence => absence.IsTimed && absence.EndUtc < absence.StartUtc))
        {
            return ResourcePlanningConstants.CapacityErrors.EndBeforeStart;
        }

        foreach (var demand in demands)
        {
            if (demand.MinutesPerDay.HasValue == demand.TotalMinutes.HasValue)
            {
                return ResourcePlanningConstants.CapacityErrors.AllocationAmount;
            }

            if ((demand.MinutesPerDay ?? demand.TotalMinutes) <= 0)
            {
                return ResourcePlanningConstants.CapacityErrors.NonPositiveAllocation;
            }

            if (demand.End < demand.Start)
            {
                return ResourcePlanningConstants.CapacityErrors.EndBeforeStart;
            }
        }

        return null;
    }

    private static List<ResolvedShift> ResolveShifts(CapacityInput input, DateTimeZone zone, DateOnly spanStart, DateOnly spanEnd)
    {
        var shifts = new List<ResolvedShift>();

        foreach (var pattern in input.ShiftPatterns)
        {
            for (var date = spanStart; date <= spanEnd; date = date.AddDays(1))
            {
                if (pattern.Days.Contains(date.DayOfWeek))
                {
                    shifts.Add(Local(zone, date, pattern.Start, pattern.End, pattern.BreakMinutes));
                }
            }
        }

        foreach (var shift in input.Shifts)
        {
            ResolvedShift resolved;

            if (shift.Date is { } date && shift.Start is { } start && shift.End is { } end)
            {
                resolved = Local(zone, date, start, end, shift.BreakMinutes);
            }
            else if (shift.StartUtc is { } startUtc && shift.EndUtc is { } endUtc)
            {
                var localStart = Instant.FromDateTimeUtc(DateTime.SpecifyKind(startUtc, DateTimeKind.Utc)).InZone(zone).LocalDateTime;

                resolved = new ResolvedShift(new DateOnly(localStart.Year, localStart.Month, localStart.Day), startUtc, endUtc, shift.BreakMinutes, endUtc > startUtc);
            }
            else
            {
                continue;
            }

            if (resolved.Date >= spanStart && resolved.Date <= spanEnd)
            {
                shifts.Add(resolved);
            }
        }

        return shifts;
    }

    // A shift in wall times: one whose end is not after its start ends the next day; a start equal to the end is no
    // shift at all.
    private static ResolvedShift Local(DateTimeZone zone, DateOnly date, TimeOnly start, TimeOnly end, int breakMinutes)
    {
        var startUtc = ToUtc(zone, date, start);
        var endUtc = ToUtc(zone, end > start ? date : date.AddDays(1), end);

        return new ResolvedShift(date, startUtc, endUtc, breakMinutes, end != start);
    }

    private static DateTime ToUtc(DateTimeZone zone, DateOnly date, TimeOnly time)
        => CalendarTime.ToUtc(new LocalDateTime(date.Year, date.Month, date.Day, time.Hour, time.Minute, time.Second), zone);

    private static bool Overlaps(IEnumerable<ResolvedShift> shifts)
    {
        DateTime? latestEnd = null;

        foreach (var shift in shifts.OrderBy(shift => shift.StartUtc))
        {
            if (latestEnd is { } end && shift.StartUtc < end)
            {
                return true;
            }

            latestEnd = latestEnd is null || shift.EndUtc > latestEnd ? shift.EndUtc : latestEnd;
        }

        return false;
    }

    private static List<(DateTime Start, DateTime End)> MergeTimedAbsences(IEnumerable<CapacityAbsence> absences)
    {
        var merged = new List<(DateTime Start, DateTime End)>();

        foreach (var (start, end) in absences
            .Where(absence => absence.IsTimed && absence.EndUtc > absence.StartUtc)
            .Select(absence => (absence.StartUtc.Value, absence.EndUtc.Value))
            .OrderBy(span => span.Item1))
        {
            if (merged.Count > 0 && start <= merged[^1].End)
            {
                merged[^1] = (merged[^1].Start, end > merged[^1].End ? end : merged[^1].End);
            }
            else
            {
                merged.Add((start, end));
            }
        }

        return merged;
    }

    private static int CapacityOf(CapacityInput input, DateTimeZone zone, DateOnly date, WorkCalendar calendar, ILookup<DateOnly, ResolvedShift> shiftsByDate, List<(DateTime Start, DateTime End)> timed)
    {
        if (input.Holidays.Contains(date)
            || input.Absences.Any(absence => absence.IsWholeDay && absence.Date == date)
            || input.TimeOff.Any(range => range.Contains(date)))
        {
            return 0;
        }

        long gross = 0;
        var spans = new List<(DateTime Start, DateTime End)>();

        if (input.HasShifts)
        {
            foreach (var shift in shiftsByDate[date])
            {
                gross += shift.Minutes - shift.BreakMinutes;
                spans.Add((shift.StartUtc, shift.EndUtc));
            }
        }
        else if (calendar.ContractMinutesOn(date.DayOfWeek) is var minutes and > 0)
        {
            var start = ToUtc(zone, date, ResourcePlanningConstants.ContractDayStart);

            gross = minutes;
            spans.Add((start, start.AddMinutes(minutes)));
        }

        long overlap = 0;

        foreach (var (spanStart, spanEnd) in spans)
        {
            foreach (var (absenceStart, absenceEnd) in timed)
            {
                var start = absenceStart > spanStart ? absenceStart : spanStart;
                var end = absenceEnd < spanEnd ? absenceEnd : spanEnd;

                if (end > start)
                {
                    overlap += (long)(end - start).TotalMinutes;
                }
            }
        }

        long partial = input.Absences.Where(absence => absence.Date == date && absence.Minutes.HasValue).Sum(absence => (long)absence.Minutes.Value);

        return (int)Math.Max(0, gross - overlap - partial);
    }

    private static List<(DateOnly Date, int Minutes)> Spread(CapacityDemand demand, WorkCalendar calendar)
    {
        var days = new List<DateOnly>();

        for (var date = demand.Start; date <= demand.End; date = date.AddDays(1))
        {
            if (calendar.IsWorkingDay(date))
            {
                days.Add(date);
            }
        }

        if (demand.MinutesPerDay is { } perDay)
        {
            return [.. days.Select(date => (date, perDay))];
        }

        if (days.Count == 0)
        {
            if (!demand.SpreadOverAnyDay)
            {
                return null;
            }

            for (var date = demand.Start; date <= demand.End; date = date.AddDays(1))
            {
                days.Add(date);
            }
        }

        var total = demand.TotalMinutes ?? 0;
        var share = total / days.Count;
        var remainder = total % days.Count;

        return [.. days.Select((date, index) => (date, share + (index < remainder ? 1 : 0)))];
    }

    private static CapacityResult Failed(string error)
        => new() { Error = error };

    private sealed record ResolvedShift(DateOnly Date, DateTime StartUtc, DateTime EndUtc, int BreakMinutes, bool HasLength)
    {
        public long Minutes => (long)Math.Round((EndUtc - StartUtc).TotalMinutes);

        public bool Valid => HasLength && EndUtc > StartUtc && BreakMinutes < Minutes;
    }

    // Which dates have scheduled work: a contract day with minutes, or a date a shift starts on, that is not a holiday.
    private sealed class WorkCalendar
    {
        private readonly CapacityInput _input;
        private readonly ILookup<DateOnly, ResolvedShift> _shifts;
        private readonly int[] _contract = new int[7];

        public WorkCalendar(CapacityInput input, ILookup<DateOnly, ResolvedShift> shifts)
        {
            _input = input;
            _shifts = shifts;

            if (input.ContractMinutesPerDay is { } perDay)
            {
                foreach (var day in input.WorkDays.Distinct())
                {
                    _contract[(int)day] = perDay;
                }
            }
            else if (input.ContractMinutesPerWeek is { } perWeek)
            {
                var days = _week.Where(input.WorkDays.Contains).ToList();

                for (var index = 0; index < days.Count; index++)
                {
                    _contract[(int)days[index]] = (perWeek / days.Count) + (index < perWeek % days.Count ? 1 : 0);
                }
            }
        }

        public int ContractMinutesOn(DayOfWeek day)
            => _contract[(int)day];

        public bool IsWorkingDay(DateOnly date)
            => !_input.Holidays.Contains(date) && (_input.HasShifts ? _shifts[date].Any() : ContractMinutesOn(date.DayOfWeek) > 0);
    }
}
