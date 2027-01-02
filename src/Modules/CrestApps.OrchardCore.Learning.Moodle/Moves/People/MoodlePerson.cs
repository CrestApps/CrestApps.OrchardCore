using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// An account of Moodle, with its email as it is compared.
/// </summary>
/// <param name="Record">The row in Moodle.</param>
/// <param name="EmailKey">The email in lower case, or <see langword="null"/> when it has none that can be used.</param>
internal sealed record MoodlePerson(MoodleRecord Record, string EmailKey)
{
    /// <summary>
    /// The user name of the account Moodle gives its visitors.
    /// </summary>
    private const string GuestName = "guest";

    /// <summary>
    /// Gets the id in Moodle.
    /// </summary>
    public string Id => Record.Id;

    /// <summary>
    /// Gets whether it is the account of visitors, which is nobody's.
    /// </summary>
    public bool IsGuest => Record.Get("username") == GuestName;

    /// <summary>
    /// Gets whether Moodle deleted it. Moodle then keeps the row without the email.
    /// </summary>
    public bool IsDeleted => Record.GetFlag("deleted");

    /// <summary>
    /// Gets whether a user here can be made of it.
    /// </summary>
    public bool IsUsable => !IsGuest && !IsDeleted && EmailKey is not null;

    /// <summary>
    /// Gets whether Moodle itself checks the password of the person. With any other way to sign in, such as LDAP, Moodle
    /// has none, or an old one that no longer counts.
    /// </summary>
    public bool HasMoodlePassword => Record.Get("auth") is "manual" or "email" && !string.IsNullOrEmpty(Record.Get("password"));

    /// <summary>
    /// Gets the first and last name.
    /// </summary>
    public string FullName => $"{Record.Get("firstname")} {Record.Get("lastname")}".Trim();
}
