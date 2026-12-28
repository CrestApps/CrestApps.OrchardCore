using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Timeline;

/// <summary>
/// Makes the id of an entry brought in from somewhere else from where it came from, so importing the same thing twice
/// finds the entry already stored instead of adding it again.
/// </summary>
public static class TimelineEntryIds
{
    /// <summary>
    /// Returns the id for an entry from its source, such as the record and the old note's id.
    /// </summary>
    /// <param name="parts">What identifies the source; the same parts always give the same id.</param>
    /// <returns>A 26-character id.</returns>
    public static string FromSource(params string[] parts)
        => StableIds.From(parts);
}
