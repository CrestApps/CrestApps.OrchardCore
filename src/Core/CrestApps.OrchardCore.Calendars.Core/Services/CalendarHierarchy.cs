using CrestApps.OrchardCore.Calendars.Models;

namespace CrestApps.OrchardCore.Calendars.Core.Services;

/// <summary>
/// Walks the parent and child links of resource calendars (<see cref="Calendar.ParentCalendarId"/>), such as a ground and the
/// fields it splits into. Bookings of a calendar limit the calendars above and below it, never the ones beside it.
/// </summary>
public sealed class CalendarHierarchy
{
    /// <summary>
    /// The most levels a hierarchy may have. It stops a walk through links a broken import left in a circle.
    /// </summary>
    public const int MaxDepth = 10;

    private readonly ICalendarStore _calendarStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="CalendarHierarchy"/> class.
    /// </summary>
    /// <param name="calendarStore">The calendar store.</param>
    public CalendarHierarchy(ICalendarStore calendarStore)
    {
        _calendarStore = calendarStore;
    }

    /// <summary>
    /// Lists the calendars a calendar is a part of, nearest first.
    /// </summary>
    /// <param name="calendar">The calendar.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>The parent, its parent and so on; empty when the calendar has no parent.</returns>
    public async Task<IReadOnlyList<Calendar>> GetAncestorsAsync(Calendar calendar, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(calendar);

        var result = new List<Calendar>();
        var seen = new HashSet<string>(StringComparer.Ordinal) { calendar.ItemId };
        var parentId = calendar.ParentCalendarId;

        while (!string.IsNullOrEmpty(parentId) && result.Count < MaxDepth && seen.Add(parentId))
        {
            var parent = await _calendarStore.FindByIdAsync(parentId, cancellationToken);

            if (parent is null)
            {
                break;
            }

            result.Add(parent);
            parentId = parent.ParentCalendarId;
        }

        return result;
    }

    /// <summary>
    /// Lists the calendars that are parts of a calendar, at every level below it.
    /// </summary>
    /// <param name="calendar">The calendar.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>The children, their children and so on; empty when nothing is part of the calendar.</returns>
    public async Task<IReadOnlyList<Calendar>> GetDescendantsAsync(Calendar calendar, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(calendar);

        var result = new List<Calendar>();
        var seen = new HashSet<string>(StringComparer.Ordinal) { calendar.ItemId };
        var level = new List<string> { calendar.ItemId };

        for (var depth = 0; depth < MaxDepth && level.Count > 0; depth++)
        {
            var children = await _calendarStore.ListChildrenAsync(level, cancellationToken);

            level = [];

            foreach (var child in children)
            {
                if (seen.Add(child.ItemId))
                {
                    result.Add(child);
                    level.Add(child.ItemId);
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Counts the levels of parts under a calendar: 0 when nothing is part of it, 1 when it only has children, and so on.
    /// </summary>
    /// <param name="calendar">The calendar.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>The number of levels.</returns>
    public async Task<int> CountLevelsBelowAsync(Calendar calendar, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(calendar);

        var seen = new HashSet<string>(StringComparer.Ordinal) { calendar.ItemId };
        var level = new List<string> { calendar.ItemId };
        var levels = 0;

        while (levels < MaxDepth && level.Count > 0)
        {
            var children = await _calendarStore.ListChildrenAsync(level, cancellationToken);

            level = children.Where(child => seen.Add(child.ItemId)).Select(child => child.ItemId).ToList();

            if (level.Count > 0)
            {
                levels++;
            }
        }

        return levels;
    }

    /// <summary>
    /// Gets, for each calendar, the calendars above and below it.
    /// </summary>
    /// <param name="calendars">The calendars.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>Each calendar's id with its ancestors and descendants.</returns>
    public async Task<IReadOnlyDictionary<string, CalendarRelatives>> GetRelativesAsync(IEnumerable<Calendar> calendars, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(calendars);

        var result = new Dictionary<string, CalendarRelatives>(StringComparer.Ordinal);

        foreach (var calendar in calendars)
        {
            if (calendar is null || result.ContainsKey(calendar.ItemId))
            {
                continue;
            }

            // Only resource calendars have parts, so other calendars skip the queries.
            result[calendar.ItemId] = calendar.OwnerKind == CalendarOwnerKind.Resource
                ? new CalendarRelatives(await GetAncestorsAsync(calendar, cancellationToken), await GetDescendantsAsync(calendar, cancellationToken))
                : CalendarRelatives.None;
        }

        return result;
    }

    /// <summary>
    /// Gets the ids of calendars with every calendar above or below them.
    /// </summary>
    /// <param name="calendarIds">The calendar ids.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>The ids with their relatives' ids, each once, in ordinal order.</returns>
    public async Task<IReadOnlyList<string>> GetLinkedCalendarIdsAsync(IEnumerable<string> calendarIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(calendarIds);

        var ids = calendarIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();

        if (ids.Count == 0)
        {
            return [];
        }

        var result = new SortedSet<string>(ids, StringComparer.Ordinal);
        var calendars = await _calendarStore.GetAsync(ids, cancellationToken);

        foreach (var relatives in (await GetRelativesAsync(calendars, cancellationToken)).Values)
        {
            foreach (var relative in relatives.All)
            {
                result.Add(relative.ItemId);
            }
        }

        return [.. result];
    }
}

/// <summary>
/// The calendars above and below a calendar.
/// </summary>
/// <param name="Ancestors">The calendars it is a part of, nearest first.</param>
/// <param name="Descendants">The calendars that are parts of it, at every level.</param>
public sealed record CalendarRelatives(IReadOnlyList<Calendar> Ancestors, IReadOnlyList<Calendar> Descendants)
{
    /// <summary>
    /// Gets the relatives of a calendar that has none.
    /// </summary>
    public static CalendarRelatives None { get; } = new([], []);

    /// <summary>
    /// Gets the ancestors and the descendants together.
    /// </summary>
    public IEnumerable<Calendar> All => Ancestors.Concat(Descendants);
}
