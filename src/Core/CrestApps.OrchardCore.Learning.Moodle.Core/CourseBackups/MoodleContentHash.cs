using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Tells whether what a course backup holds was changed in Moodle. Two backups of one course are never the same file, and
/// they hold what people did in it, so only what an author writes is looked at.
/// </summary>
public static class MoodleContentHash
{
    // Moodle encrypts these values of an outside tool anew in every backup.
    private static readonly HashSet<string> _encrypted = new(StringComparer.Ordinal) { "resourcekey", "password" };

    private static readonly JsonSerializerOptions _options = new()
    {
        IncludeFields = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { LeaveOut } },
    };

    /// <summary>
    /// Gets the hash of the settings of a course, its sections, and which activities are in them. What the activities
    /// hold is not part of it.
    /// </summary>
    /// <param name="backup">The backup.</param>
    /// <returns>The hash.</returns>
    public static string OfCourse(MoodleBackup backup)
    {
        ArgumentNullException.ThrowIfNull(backup);

        return Compute(backup.Course, backup.Sections, FilesOf(backup, file => file.Component == "course"));
    }

    /// <summary>
    /// Gets the hash of an activity, with the questions a quiz asks and draws from.
    /// </summary>
    /// <param name="backup">The backup.</param>
    /// <param name="activity">The activity.</param>
    /// <returns>The hash.</returns>
    public static string OfActivity(MoodleBackup backup, MoodleActivity activity)
    {
        ArgumentNullException.ThrowIfNull(backup);
        ArgumentNullException.ThrowIfNull(activity);

        var drawn = activity.Slots
            .Where(slot => !string.IsNullOrEmpty(slot.RandomCategoryId))
            .SelectMany(backup.RandomCategories)
            .Distinct()
            .ToList();
        var questions = activity.Slots
            .Select(slot => string.IsNullOrEmpty(slot.BankEntryId) ? null : backup.FindQuestion(slot.BankEntryId))
            .Where(question => question is not null)
            .Concat(drawn.SelectMany(category => category.Questions))
            .Distinct();

        // What people wrote has files too: each belongs to a post, an entry or an answer, whose number the file has. Of
        // what comes along, only the questions of a feedback form number the files of their author.
        var files = activity.Files.Where(file =>
            file.Component == "mod_" + activity.ModuleName &&
            (file.ItemId is null or "" or "0" || activity.ModuleName == "feedback"));

        return Compute(
            activity,
            activity.Settings.Where(pair => activity.ModuleName != "lti" || !_encrypted.Contains(pair.Key)).ToList(),
            activity.Records
                .Where(pair => pair.Key != "ltitypesconfigencrypted")
                .Select(pair => (pair.Key, Values: pair.Value.Where(values => !values.ContainsKey("userid")).ToList()))
                .Where(pair => pair.Values.Count > 0)
                .ToList(),
            Order(files),
            questions.Select(question => OfQuestion(backup, question)).ToList(),
            drawn.Select(category => (category.Id, category.Name)).ToList());
    }

    /// <summary>
    /// Gets the hash of a question.
    /// </summary>
    /// <param name="backup">The backup.</param>
    /// <param name="question">The question.</param>
    /// <returns>The hash.</returns>
    public static string OfQuestion(MoodleBackup backup, MoodleQuestion question)
    {
        ArgumentNullException.ThrowIfNull(backup);
        ArgumentNullException.ThrowIfNull(question);

        return Compute(
            question,
            FilesOf(backup, file => file.Component == "question" && file.ItemId == question.Id && file.FileArea?.StartsWith("response_", StringComparison.Ordinal) != true));
    }

    private static List<MoodleFile> FilesOf(MoodleBackup backup, Func<MoodleFile, bool> predicate)
        => Order(backup.Files.Values.Where(predicate));

    private static List<MoodleFile> Order(IEnumerable<MoodleFile> files)
        => [
            .. files
                .OrderBy(file => file.FileArea, StringComparer.Ordinal)
                .ThenBy(file => file.ItemId, StringComparer.Ordinal)
                .ThenBy(file => file.FilePath, StringComparer.Ordinal)
                .ThenBy(file => file.FileName, StringComparer.Ordinal),
        ];

    private static string Compute(params IEnumerable<object> values)
        => MoodleHash.Of(values.Select(value => JsonSerializer.Serialize(value, _options)));

    private static void LeaveOut(JsonTypeInfo type)
    {
        HashSet<string> names = type.Type == typeof(MoodleActivity) ? [nameof(MoodleActivity.Settings), nameof(MoodleActivity.Records), nameof(MoodleActivity.Files)]
            : type.Type == typeof(MoodleFile) ? [nameof(MoodleFile.Id), nameof(MoodleFile.UserId)]
            : [];

        foreach (var property in type.Properties.Where(property => names.Contains(property.Name)).ToList())
        {
            type.Properties.Remove(property);
        }
    }
}
