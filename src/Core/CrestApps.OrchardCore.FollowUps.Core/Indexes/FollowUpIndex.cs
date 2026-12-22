using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.FollowUps.Core.Indexes;

/// <summary>
/// The index the follow-ups of a record and the follow-ups list are found by.
/// </summary>
public sealed class FollowUpIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the kind's name.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the record the follow-up is about, as <c>Kind:Id</c>.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the kind of the record the follow-up is about.
    /// </summary>
    public string SubjectKind { get; set; }

    /// <summary>
    /// Gets or sets who the follow-up is for, as <c>Kind:Id</c>, or <see langword="null"/> when the kind's handler decides.
    /// </summary>
    public string Recipient { get; set; }

    /// <summary>
    /// Gets or sets the follow-up's state.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets when the next scheduled step is due, in UTC, or <see langword="null"/> when none is.
    /// </summary>
    public DateTime? NextDueUtc { get; set; }

    /// <summary>
    /// Gets or sets when the follow-up was scheduled, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the follow-up's place among those of the same kind and record.
    /// </summary>
    public long Sequence { get; set; }

    /// <summary>
    /// Gets or sets when the follow-up was completed or canceled, in UTC, or <see langword="null"/> while it is open.
    /// </summary>
    public DateTime? ClosedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the follow-up last changed, in UTC.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }
}
