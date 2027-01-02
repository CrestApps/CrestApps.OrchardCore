using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TimeTracker.Core.AI;

/// <summary>
/// A block of a person's day the time suggestion proposes: one record, with the minutes of the work on it.
/// </summary>
public sealed class TimeSuggestionCandidate
{
    /// <summary>Gets or sets the record the time is for.</summary>
    public RecordRef Subject { get; set; }

    /// <summary>Gets or sets what the work was about.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the kinds of activity, such as TicketReply or CalendarEvent.</summary>
    public List<string> Kinds { get; set; } = [];

    /// <summary>Gets or sets when the first piece of work started, in UTC.</summary>
    public DateTime StartUtc { get; set; }

    /// <summary>Gets or sets when the last piece ended, in UTC.</summary>
    public DateTime EndUtc { get; set; }

    /// <summary>Gets or sets the minutes worked, overlaps counted once.</summary>
    public int Minutes { get; set; }
}
