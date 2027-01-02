namespace CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;

/// <summary>
/// The names that addresses of Moodle have for a course or an activity, next to its number. A move writes them down with
/// the record, and an old address is looked up by them.
/// </summary>
public static class MoodleAddressNames
{
    /// <summary>
    /// Names a course or an activity by its context, as the address of a file does.
    /// </summary>
    /// <param name="id">The context.</param>
    /// <returns>The name.</returns>
    public static string Context(string id)
        => "context:" + id;

    /// <summary>
    /// Names a course by one of its sections.
    /// </summary>
    /// <param name="id">The section.</param>
    /// <returns>The name.</returns>
    public static string Section(string id)
        => "section:" + id;

    /// <summary>
    /// Names a course by its short name, which ignores upper and lower case.
    /// </summary>
    /// <param name="shortName">The short name.</param>
    /// <returns>The name.</returns>
    public static string ShortName(string shortName)
        => "shortname:" + shortName?.Trim().ToUpperInvariant();

    /// <summary>
    /// Names a course by the id number its staff gave it.
    /// </summary>
    /// <param name="idNumber">The id number.</param>
    /// <returns>The name.</returns>
    public static string IdNumber(string idNumber)
        => "idnumber:" + idNumber?.Trim().ToUpperInvariant();

    /// <summary>
    /// Names an activity by its number among the activities of its kind.
    /// </summary>
    /// <param name="module">The kind, such as <c>quiz</c>.</param>
    /// <param name="id">The number.</param>
    /// <returns>The name.</returns>
    public static string Instance(string module, string id)
        => module + ":" + id;

    /// <summary>
    /// Gets every name of a course.
    /// </summary>
    /// <param name="backup">The backup of the course.</param>
    /// <returns>The names.</returns>
    public static IReadOnlyList<string> OfCourse(MoodleBackup backup)
    {
        ArgumentNullException.ThrowIfNull(backup);

        var names = backup.Sections.Where(section => !string.IsNullOrEmpty(section.Id)).Select(section => Section(section.Id)).ToList();

        if (!string.IsNullOrEmpty(backup.Course?.ContextId))
        {
            names.Add(Context(backup.Course.ContextId));
        }

        if (!string.IsNullOrWhiteSpace(backup.Course?.ShortName))
        {
            names.Add(ShortName(backup.Course.ShortName));
        }

        if (!string.IsNullOrWhiteSpace(backup.Course?.IdNumber))
        {
            names.Add(IdNumber(backup.Course.IdNumber));
        }

        return names;
    }

    /// <summary>
    /// Gets every name of an activity.
    /// </summary>
    /// <param name="activity">The activity, or <see langword="null"/>.</param>
    /// <returns>The names.</returns>
    public static IReadOnlyList<string> OfActivity(MoodleActivity activity)
    {
        var names = new List<string>();

        if (!string.IsNullOrEmpty(activity?.ContextId))
        {
            names.Add(Context(activity.ContextId));
        }

        if (!string.IsNullOrEmpty(activity?.InstanceId) && !string.IsNullOrEmpty(activity.ModuleName))
        {
            names.Add(Instance(activity.ModuleName, activity.InstanceId));
        }

        return names;
    }
}
