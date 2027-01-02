using YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Finds what a person wrote.
/// </summary>
public sealed class MoodleArchiveAuthorIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the user.
    /// </summary>
    public string UserId { get; set; }
}
