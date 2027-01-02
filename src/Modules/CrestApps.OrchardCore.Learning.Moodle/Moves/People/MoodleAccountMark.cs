using OrchardCore.Entities;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// Says on a user here that a move from Moodle made it, and which values the move wrote. A user without it was here before,
/// and a move never changes it.
/// </summary>
public sealed class MoodleAccountMark
{
    /// <summary>
    /// Gets or sets the Moodle site.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the id of the account in Moodle.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the profile fields that were written.
    /// </summary>
    public string[] Fields { get; set; } = [];

    /// <summary>
    /// Finds the mark on a user.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The mark, or <see langword="null"/>.</returns>
    public static MoodleAccountMark Find(User user)
        => user is not null && user.TryGet<MoodleAccountMark>(out var mark) ? mark : null;

    /// <summary>
    /// Gets whether the user was made of an account.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="source">The Moodle site.</param>
    /// <param name="id">The id of the account in Moodle.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    public static bool IsOn(User user, string source, string id)
        => Find(user) is { } mark && mark.Source == source && mark.Id == id;
}
