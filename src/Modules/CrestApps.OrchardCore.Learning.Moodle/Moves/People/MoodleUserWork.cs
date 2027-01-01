using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// A user to write.
/// </summary>
/// <param name="Person">The account in Moodle.</param>
/// <param name="Values">What the user gets.</param>
/// <param name="User">The user here, or <see langword="null"/> to make one.</param>
internal sealed record MoodleUserWork(MoodlePerson Person, MoodleUserValues Values, User User);
