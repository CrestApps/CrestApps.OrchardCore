namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// The filters of the follow-ups list.
/// </summary>
public sealed class FollowUpListQuery
{
    /// <summary>
    /// The state filter of open follow-ups: active or paused.
    /// </summary>
    public const string OpenState = "Open";

    /// <summary>
    /// Gets or sets the kind's name, or <see langword="null"/> for every kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the state: <see cref="OpenState"/>, a <c>FollowUpState</c> name, or <see langword="null"/> for
    /// every state.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets the latest time the next step is due, in UTC, or <see langword="null"/> for any time.
    /// </summary>
    public DateTime? DueBeforeUtc { get; set; }

    /// <summary>
    /// Gets or sets the record the follow-ups are about, as <c>Kind:Id</c>, or <see langword="null"/> for every record.
    /// </summary>
    public string Subject { get; set; }
}
