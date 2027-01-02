namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// The restrictions of a Moodle activity the site keeps: the people it is open to, a date it opens on, and the
/// conditions it has no equivalent for.
/// </summary>
public sealed class MoodleRestriction
{
    /// <summary>Gets the people, as the profile field (<c>email</c>, <c>username</c>) and its value.</summary>
    public IList<(string Field, string Value)> People { get; } = [];

    /// <summary>Gets or sets the date the activity opens on, in UTC.</summary>
    public DateTime? OpensUtc { get; set; }

    /// <summary>Gets the conditions with no equivalent, such as <c>group</c> or <c>profile:department</c>.</summary>
    public IList<string> Unsupported { get; } = [];

    /// <summary>Gets whether the activity is restricted at all.</summary>
    public bool Any => People.Count > 0 || OpensUtc is not null || Unsupported.Count > 0;
}
