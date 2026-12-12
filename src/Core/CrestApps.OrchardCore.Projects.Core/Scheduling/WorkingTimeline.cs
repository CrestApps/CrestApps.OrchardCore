using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Core.Scheduling;

/// <summary>
/// Numbers the working minutes of a calendar from a project's start: minute 0 is the first working minute at or after
/// midnight of the start day, in local wall time. Days are read as they are needed, and kept with the working minutes
/// before each, so turning a number into a time is a binary search.
/// </summary>
internal sealed class WorkingTimeline
{
    // A calendar never worked would make every search run forever.
    private const int MaxEmptyDays = 3660;

    private readonly WorkingCalendar _calendar;
    private readonly DateOnly _start;
    private readonly List<WorkingWindow[]> _days = [];
    private readonly List<int> _before = [0];

    public WorkingTimeline(WorkingCalendar calendar, DateOnly start)
    {
        _calendar = calendar;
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

        foreach (var window in _days[day])
        {
            index += Math.Clamp(minute - window.OpenMinute, 0, window.CloseMinute - window.OpenMinute);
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

        foreach (var window in _days[low])
        {
            var length = window.CloseMinute - window.OpenMinute;

            if (offset < length)
            {
                return _start.AddDays(low).ToDateTime(TimeOnly.MinValue).AddMinutes(window.OpenMinute + offset);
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
            var windows = Normalize(_calendar.WindowsOn(_start.AddDays(_days.Count)));

            _days.Add(windows);
            _before.Add(_before[^1] + windows.Sum(window => window.CloseMinute - window.OpenMinute));
        }
    }

    // Keeps the windows inside the day, in order and apart; a window that runs past midnight counts to midnight.
    private static WorkingWindow[] Normalize(IReadOnlyList<WorkingWindow> windows)
    {
        if (windows is not { Count: > 0 })
        {
            return [];
        }

        var kept = new List<WorkingWindow>();

        foreach (var window in windows.Where(window => window is not null).OrderBy(window => window.OpenMinute))
        {
            var open = Math.Clamp(window.OpenMinute, 0, 1440);
            var close = window.CloseMinute == window.OpenMinute ? 1440 : Math.Clamp(window.CloseMinute < window.OpenMinute ? 1440 : window.CloseMinute, 0, 1440);

            if (kept.Count > 0 && open < kept[^1].CloseMinute)
            {
                open = kept[^1].CloseMinute;
            }

            if (close > open)
            {
                kept.Add(new WorkingWindow(open, close));
            }
        }

        return [.. kept];
    }
}
