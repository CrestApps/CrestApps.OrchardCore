namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// What a person filled in for a field of their profile.
/// </summary>
/// <param name="Name">The short name of the field, or the column of Moodle's own table for one every site has.</param>
/// <param name="DataType">The kind of field in Moodle, or <see langword="null"/> for a column.</param>
/// <param name="Value">The value as Moodle keeps it.</param>
internal sealed record MoodleProfileValue(string Name, string DataType, string Value)
{
    /// <summary>
    /// Gets the columns of Moodle's own table that people fill in.
    /// </summary>
    public static IReadOnlyList<string> Columns { get; } = ["phone1", "phone2", "idnumber", "institution", "department", "address", "city", "country"];

    /// <summary>
    /// Gets the key of the question about the field. A field a site added may have the name of a column.
    /// </summary>
    public string Question
        => (DataType is null ? "column:" : "field:") + Name;
}
