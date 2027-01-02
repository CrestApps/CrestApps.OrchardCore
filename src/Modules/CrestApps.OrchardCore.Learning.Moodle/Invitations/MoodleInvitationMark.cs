using OrchardCore.Entities;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// Says on a user that an invitation was sent to them, so that no later wave sends it again.
/// </summary>
public sealed class MoodleInvitationMark
{
    /// <summary>
    /// Gets or sets the outreach run that sent it.
    /// </summary>
    public string RunId { get; set; }

    /// <summary>
    /// Gets or sets when it was sent, in UTC.
    /// </summary>
    public DateTime SentUtc { get; set; }

    /// <summary>
    /// Finds the mark on a user.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The mark, or <see langword="null"/>.</returns>
    public static MoodleInvitationMark Find(User user)
        => user is not null && user.TryGet<MoodleInvitationMark>(out var mark) ? mark : null;
}
