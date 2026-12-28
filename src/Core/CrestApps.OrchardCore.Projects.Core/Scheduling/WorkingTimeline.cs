using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.BusinessHours.Models;

namespace CrestApps.OrchardCore.Projects.Core.Scheduling;

/// <summary>
/// Numbers the open minutes of an hours schedule from a project's start: minute 0 is the first working minute at or after
/// midnight of the start day, in local wall time. Days are read as they are needed, and kept with the working minutes
/// before each, so turning a number into a time is a binary search.
/// </summary>
internal sealed class WorkingTimeline
{
    // A schedule that is never open would make every search run forever.
    private const int MaxEmptyDays = 3660;

    private readonly HoursSchedule _schedule;
    private readonly DateOnly _start;
    private readonly List<(int Open, int Close)[]> _days = [];
    private readonly List<int> _before = [0];

    public WorkingTimeline(HoursSchedule schedule, DateOnly start)
    {
        _schedule = schedule;
        _start = start;
    }

    /// <summary>
    /// Gets the number of the first working minute at or after a local time; negative when the time is before the
    /// project's start day.
    /// </summary>
    public int IndexAtOrAfter(DateTime local)
    {
        var date = DateOnly.FromDateTime(local);

        if (date < _start)
        {
            return -1;
        }

        var day = date.DayNumber - _start.DayNumber;

        Extend(day + 1);

        var minute = (int)(local.TimeOfDay.TotalMinutes);
        var index = _before[day];

        foreach (var (open, close) in _days[day])
        {
            index += Math.Clamp(minute - open, 0, close - open);
        }

        return index;
    }

    /// <summary>
    /// Gets the local time a working minute starts.
    /// </summary>
    public DateTime StartOfMinute(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        var empty = 0;

        while (_before[^1] <= index)
        {
            var before = _before[^1];

            Extend(_days.Count + 1);
            empty = _before[^1] == before ? empty + 1 : 0;

            if (empty > MaxEmptyDays)
            {
                throw new InvalidOperationException("The working calendar has no working time.");
            }
        }

        // The day whose minutes hold the index: the last day with fewer minutes before it than the index, plus one.
        var low = 0;
        var high = _days.Count - 1;

        while (low < high)
        {
            var middle = (low + high + 1) / 2;

            if (_before[middle] <= index)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        // Skip the days before it that have no working minutes at all.
        while (_before[low + 1] <= index)
        {
            low++;
        }

        var offset = index - _before[low];

        foreach (var (open, close) in _days[low])
        {
            var length = close - open;

            if (offset < length)
            {
                return _start.AddDays(low).ToDateTime(TimeOnly.MinValue).AddMinutes(open + offset);
            }

            offset -= length;
        }

        throw new InvalidOperationException("The working timeline lost a minute.");
    }

    /// <summary>
    /// Gets the local time a working minute ends.
    /// </summary>
    public DateTime EndOfMinute(int index)
        => StartOfMinute(index).AddMinutes(1);

    private void Extend(int days)
    {
        while (_days.Count < days)
        {
            var stretches = StretchesOn(_schedule, _start.AddDays(_days.Count));

            _days.Add(stretches);
            _before.Add(_before[^1] + stretches.Sum(stretch => stretch.Close - stretch.Open));
        }
    }

    // The open stretches of a day, in order and apart. The evaluator cuts a window that runs past midnight in two, so the
    // rest of a night shift counts on the next day.
    private static (int Open, int Close)[] StretchesOn(HoursSchedule schedule, DateOnly date)
    {
        var kept = new List<(int Open, int Close)>();

        foreach (var (start, close) in HoursScheduleEvaluator.GetDayStretches(schedule, date).OrderBy(stretch => stretch.Open))
        {
            var open = kept.Count > 0 ? Math.Max(start, kept[^1].Close) : start;

            if (close > open)
            {
                kept.Add((open, close));
            }
        }

        return [.. kept];
    }
}
