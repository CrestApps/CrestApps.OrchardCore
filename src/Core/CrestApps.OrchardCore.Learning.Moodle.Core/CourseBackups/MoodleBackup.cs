namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// A Moodle course backup (<c>.mbz</c>), read from the folder it was extracted to.
/// </summary>
public sealed class MoodleBackup
{
    /// <summary>
    /// Gets or sets the folder the backup was extracted to.
    /// </summary>
    public string Folder { get; set; }

    /// <summary>
    /// Gets or sets the file name Moodle gave the backup, such as <c>backup-moodle2-course-12-safety-20240115-0800.mbz</c>.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets a short key of the Moodle site the backup was made on, from its site identifier.
    /// </summary>
    public string SiteKey { get; set; }

    /// <summary>
    /// Gets or sets the address of the Moodle site.
    /// </summary>
    public string WwwRoot { get; set; }

    /// <summary>
    /// Gets or sets the Moodle release, such as <c>4.2 (Build: 20230424)</c>.
    /// </summary>
    public string Release { get; set; }

    /// <summary>
    /// Gets or sets the course.
    /// </summary>
    public MoodleCourse Course { get; set; }

    /// <summary>
    /// Gets or sets the sections, in course order.
    /// </summary>
    public IList<MoodleSection> Sections { get; set; } = [];

    /// <summary>
    /// Gets or sets the activities, in the order of their sections and of each section's sequence.
    /// </summary>
    public IList<MoodleActivity> Activities { get; set; } = [];

    /// <summary>
    /// Gets or sets the question bank categories of the course and the questions they hold.
    /// </summary>
    public IList<MoodleQuestionCategory> QuestionCategories { get; set; } = [];

    /// <summary>
    /// Gets or sets the files of the backup, by id.
    /// </summary>
    public IDictionary<string, MoodleFile> Files { get; set; } = new Dictionary<string, MoodleFile>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the source identifier of the course, such as <c>moodle:1a2b3c4d5e6f:course:12</c>.
    /// </summary>
    public string CourseSource => $"moodle:{SiteKey}:course:{Course?.Id}";

    /// <summary>
    /// Gets the source identifier of an activity of the course.
    /// </summary>
    /// <param name="moduleId">The course module id.</param>
    /// <returns>The identifier, such as <c>moodle:1a2b3c4d5e6f:course:12:cm:345</c>.</returns>
    public string ActivitySource(string moduleId) => $"{CourseSource}:cm:{moduleId}";

    /// <summary>
    /// Gets the source identifier of a question.
    /// </summary>
    /// <param name="bankEntryId">The question bank entry id.</param>
    /// <returns>The identifier, such as <c>moodle:1a2b3c4d5e6f:question:55</c>.</returns>
    public string QuestionSource(string bankEntryId) => $"moodle:{SiteKey}:question:{bankEntryId}";

    /// <summary>
    /// Gets the path of a file's content in the extracted backup (<c>files/</c>, the first two characters of its hash,
    /// and its hash), or <see langword="null"/> when the backup does not have it.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The full path.</returns>
    public string GetContentPath(MoodleFile file)
        => GetContentPath(Folder, file?.ContentHash);

    // The same, from the folder of a backup and a hash.
    internal static string GetContentPath(string folder, string contentHash)
    {
        if (contentHash is not { Length: >= 3 } hash || !hash.All(char.IsAsciiLetterOrDigit))
        {
            return null;
        }

        var path = Path.Combine(folder, "files", hash[..2], hash);

        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// Finds an activity by its course module id.
    /// </summary>
    /// <param name="moduleId">The id.</param>
    /// <returns>The activity, or <see langword="null"/>.</returns>
    public MoodleActivity FindActivity(string moduleId)
        => Activities.FirstOrDefault(activity => activity.ModuleId == moduleId);

    /// <summary>
    /// Gets the question categories a random question of a quiz may come from.
    /// </summary>
    /// <param name="slot">The slot of the random question.</param>
    /// <returns>The category, and the ones under it when the slot takes them too.</returns>
    public IReadOnlyList<MoodleQuestionCategory> RandomCategories(MoodleQuizSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);

        var found = QuestionCategories.Where(category => category.Id == slot.RandomCategoryId).ToList();

        for (var index = 0; slot.RandomIncludesSubcategories && index < found.Count; index++)
        {
            found.AddRange(QuestionCategories.Where(category => category.ParentId == found[index].Id && !found.Contains(category)).ToList());
        }

        return found;
    }

    /// <summary>
    /// Finds the latest version of a question by its bank entry id.
    /// </summary>
    /// <param name="bankEntryId">The id.</param>
    /// <returns>The question, or <see langword="null"/>.</returns>
    public MoodleQuestion FindQuestion(string bankEntryId)
        => QuestionCategories.SelectMany(category => category.Questions).FirstOrDefault(question => question.BankEntryId == bankEntryId);
}
