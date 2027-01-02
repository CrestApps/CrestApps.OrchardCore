using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// The rows that belong to content of several kinds: the files, the comments and the fields of databases. They are read
/// once for a source.
/// </summary>
internal sealed class MoodleArchiveRows
{
    // The areas whose files know the row they belong to.
    private static readonly HashSet<string> _ofRows = new(StringComparer.Ordinal)
    {
        "mod_forum/post",
        "mod_forum/attachment",
        "mod_glossary/entry",
        "mod_glossary/attachment",
        "mod_wiki/attachments",
        "mod_data/content",
        "mod_book/chapter",
        "mod_lesson/page_contents",
    };

    // The areas an activity has once. Their files know the activity by its context alone.
    private static readonly HashSet<string> _ofActivities = new(StringComparer.Ordinal) { "mod_folder/content", "mod_lesson/mediafile" };

    // What the comments an item of the archive can have are about. Others are about submissions, or come from plug-ins.
    private static readonly HashSet<string> _commented = new(StringComparer.Ordinal) { "wiki_page", "database_entry", "glossary_entry" };

    private readonly ILookup<string, MoodleRecord> _files;
    private readonly ILookup<string, MoodleRecord> _comments;
    private readonly Dictionary<string, MoodleRecord> _fields;

    private MoodleArchiveRows(ILookup<string, MoodleRecord> files, ILookup<string, MoodleRecord> comments, Dictionary<string, MoodleRecord> fields)
    {
        _files = files;
        _comments = comments;
        _fields = fields;
    }

    /// <summary>
    /// Gets the rows of a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The rows.</returns>
    public static Task<MoodleArchiveRows> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync(nameof(MoodleArchiveRows), ReadAsync);

    /// <summary>
    /// Gets whether a comment belongs to nothing the archive keeps.
    /// </summary>
    /// <param name="comment">The comment.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool IsLoose(MoodleRecord comment)
        => !_commented.Contains(comment.Get("commentarea") ?? string.Empty);

    /// <summary>
    /// Finds the files of a row.
    /// </summary>
    /// <param name="area">The component and the file area.</param>
    /// <param name="id">The id of the row.</param>
    /// <returns>The rows of the files.</returns>
    public IEnumerable<MoodleRecord> FindFiles(string area, string id)
        => _files[$"{area}/{id}"];

    /// <summary>
    /// Finds the files of an activity itself.
    /// </summary>
    /// <param name="area">The component and the file area.</param>
    /// <param name="contextId">The context of the activity.</param>
    /// <returns>The rows of the files.</returns>
    public IEnumerable<MoodleRecord> FindActivityFiles(string area, string contextId)
        => string.IsNullOrEmpty(contextId) ? [] : _files[$"{area}@{contextId}"];

    /// <summary>
    /// Finds the comments on a row, as texts that answer the first.
    /// </summary>
    /// <param name="area">The area of comments.</param>
    /// <param name="id">The id of the row.</param>
    /// <returns>The texts.</returns>
    public IEnumerable<MoodleArchiveDraftPost> FindComments(string area, string id)
        => _comments[$"{area}/{id}"]
            .OrderBy(comment => comment.GetNumber("timecreated"))
            .Select(comment => new MoodleArchiveDraftPost("comment-" + comment.Id, comment.Get("content"), comment.Get("format"), comment.GetTimeUtc("timecreated")) { PersonId = comment.Get("userid"), Row = comment });

    /// <summary>
    /// Finds a field of a database.
    /// </summary>
    /// <param name="id">The field.</param>
    /// <returns>The row, or <see langword="null"/>.</returns>
    public MoodleRecord FindField(string id)
        => _fields.GetValueOrDefault(id ?? string.Empty);

    private static async Task<MoodleArchiveRows> ReadAsync(IMoodleRecordSource source)
    {
        var files = new List<(string Key, MoodleRecord File)>();
        var comments = new List<MoodleRecord>();
        var fields = new Dictionary<string, MoodleRecord>(StringComparer.Ordinal);

        if (source.Tables.Contains(MoodleTables.Files))
        {
            await foreach (var file in source.ReadAsync(MoodleTables.Files))
            {
                // Moodle has a row named "." for each folder.
                if (file.Get("filename") is not null and not "." && file.Get("contenthash") is not null && GetKey(file) is { } key)
                {
                    files.Add((key, file));
                }
            }
        }

        if (source.Tables.Contains(MoodleTables.Comments))
        {
            await foreach (var comment in source.ReadAsync(MoodleTables.Comments))
            {
                comments.Add(comment);
            }
        }

        if (source.Tables.Contains(MoodleTables.DatabaseFields))
        {
            await foreach (var field in source.ReadAsync(MoodleTables.DatabaseFields))
            {
                fields[field.Id] = field;
            }
        }

        return new MoodleArchiveRows(
            files.ToLookup(file => file.Key, file => file.File, StringComparer.Ordinal),
            comments.ToLookup(comment => $"{comment.Get("commentarea")}/{comment.Get("itemid")}", StringComparer.Ordinal),
            fields);
    }

    private static string GetKey(MoodleRecord file)
    {
        var area = $"{file.Get("component")}/{file.Get("filearea")}";

        return _ofRows.Contains(area) ? $"{area}/{file.Get("itemid")}"
            : _ofActivities.Contains(area) || (area.StartsWith("mod_", StringComparison.Ordinal) && area.EndsWith("/intro", StringComparison.Ordinal)) ? $"{area}@{file.Get("contextid")}"
            : null;
    }
}
