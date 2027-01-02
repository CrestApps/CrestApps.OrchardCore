namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// The questions about people and what can be answered.
/// </summary>
internal static class MoodlePeopleAnswers
{
    /// <summary>
    /// What to do with people who have a user here.
    /// </summary>
    public const string Existing = "people:existing";

    /// <summary>
    /// What new users are named.
    /// </summary>
    public const string UserName = "people:username";

    /// <summary>
    /// Whether people keep their password.
    /// </summary>
    public const string Password = "people:password";

    /// <summary>
    /// The password of Moodle works until the first sign-in here replaces it.
    /// </summary>
    public const string Keep = "keep";

    /// <summary>
    /// Their records go to the user here only when that user proved to have the email.
    /// </summary>
    public const string Confirmed = "confirmed";

    /// <summary>
    /// Their records go to the user here.
    /// </summary>
    public const string Match = "match";

    /// <summary>
    /// They are left out.
    /// </summary>
    public const string Skip = "skip";

    /// <summary>
    /// The user name of Moodle.
    /// </summary>
    public const string MoodleName = "moodle";

    /// <summary>
    /// The email.
    /// </summary>
    public const string Email = "email";

    /// <summary>
    /// The accounts with one email are one person.
    /// </summary>
    public const string Merge = "merge";

    /// <summary>
    /// None of the accounts with one email is brought.
    /// </summary>
    public const string None = "none";

    /// <summary>
    /// Starts the answer that names the one account to bring.
    /// </summary>
    public const string OnlyPrefix = "only:";
}
