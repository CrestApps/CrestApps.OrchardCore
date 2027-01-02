namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// A field of the users here that can take what people filled in in Moodle.
/// </summary>
/// <param name="Type">The custom user settings type it belongs to, or <see langword="null"/> for the phone number.</param>
/// <param name="Part">The part.</param>
/// <param name="Field">The name of the field.</param>
/// <param name="FieldType">The kind of field.</param>
/// <param name="Title">What people read.</param>
internal sealed record MoodleProfileTarget(string Type, string Part, string Field, string FieldType, string Title)
{
    /// <summary>
    /// The phone number of the user.
    /// </summary>
    public const string Phone = "phone";

    /// <summary>
    /// Gets what is saved as the answer.
    /// </summary>
    public string Value
        => Type is null ? Phone : $"{Type}.{Part}.{Field}";
}
