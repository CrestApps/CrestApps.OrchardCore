namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// The names the invitations go by in the outreach engine.
/// </summary>
internal static class MoodleInvitationConstants
{
    /// <summary>
    /// The kind of record that owns a run: a move, by its id.
    /// </summary>
    public const string OwnerType = "MoodleMove";

    /// <summary>
    /// The audience source, renderer and sender.
    /// </summary>
    public const string Name = "MoodleInvitation";

    /// <summary>
    /// The most people who can be invited in an hour.
    /// </summary>
    public const int MaximumPerHour = 1200;

    /// <summary>
    /// How many people are invited in an hour unless somebody says otherwise.
    /// </summary>
    public const int DefaultPerHour = 200;
}
