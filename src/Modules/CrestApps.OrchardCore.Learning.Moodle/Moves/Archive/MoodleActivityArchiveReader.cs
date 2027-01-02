using System.Net;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Reads what is written in the activities that are not imported: their description, the chapters of books, the pages of
/// lessons and the files of folders.
/// </summary>
internal sealed class MoodleActivityArchiveReader : IMoodleArchiveReader
{
    private const string Type = "modulename";
    private const string FormatHtml = "1";

    private static readonly (string Table, string Children, string Column)[] _activities =
    [
        (MoodleTables.Forums, null, null),
        (MoodleTables.Glossaries, null, null),
        (MoodleTables.Wikis, null, null),
        (MoodleTables.Databases, null, null),
        (MoodleTables.Books, MoodleTables.BookChapters, "bookid"),
        (MoodleTables.Lessons, MoodleTables.LessonPages, "lessonid"),
        (MoodleTables.Folders, null, null),
        (MoodleTables.Workshops, null, null),
        (MoodleTables.ExternalTools, null, null),
        (MoodleTables.Chats, null, null),
        (MoodleTables.PresetSurveys, null, null),
        (MoodleTables.InteractiveActivities, null, null),
        (MoodleTables.Meetings, null, null),
    ];

    /// <summary>
    /// Gets whether the archive keeps what an activity holds.
    /// </summary>
    /// <param name="module">The kind of activity, as Moodle names it.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool Keeps(string module)
        => Array.Exists(_activities, activity => activity.Table == module);

    /// <inheritdoc />
    public string Kind => MoodleLedgerKinds.ArchivedActivities;

    /// <inheritdoc />
    public bool CanRead(IMoodleRecordSource source)
        => _activities.Any(activity => source.Tables.Contains(activity.Table));

    /// <inheritdoc />
    public async IAsyncEnumerable<MoodleRecord> ReadAsync(IMoodleRecordSource source, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var rows = await MoodleArchiveRows.GetAsync(source);

        foreach (var (table, children, column) in _activities.Where(activity => source.Tables.Contains(activity.Table)))
        {
            await foreach (var record in source.ReadWithChildrenAsync(table, children is not null && source.Tables.Contains(children) ? [(children, column)] : [], cancellationToken))
            {
                if (record.Get("coursemoduleid") is not { Length: > 0 } moduleId)
                {
                    continue;
                }

                var activity = new MoodleRecord(Kind, moduleId, new Dictionary<string, string>(record.Values, StringComparer.Ordinal) { [Type] = table }).With(record.Children);

                // Many activities have a name and nothing else.
                if (Build(activity, rows).Posts.Count > 0)
                {
                    yield return activity;
                }
            }
        }
    }

    /// <inheritdoc />
    public MoodleArchiveDraft Build(MoodleRecord record, MoodleArchiveRows rows)
    {
        var type = record.Get(Type);
        var context = record.Get("contextid");
        var text = string.Concat(DescribeIntro(record), Link(record.Get("toolurl")));
        var files = rows.FindActivityFiles($"mod_{type}/intro", context)
            .Concat(rows.FindActivityFiles($"mod_{type}/content", context))
            .Concat(rows.FindActivityFiles($"mod_{type}/mediafile", context))
            .ToList();
        var posts = new List<MoodleArchiveDraftPost>();

        if (text.Length > 0 || files.Count > 0)
        {
            posts.Add(new MoodleArchiveDraftPost("intro", text, FormatHtml, record.GetTimeUtc("timemodified")) { Files = files });
        }

        posts.AddRange(record.ChildrenOf(MoodleTables.BookChapters)
            .OrderBy(chapter => chapter.GetNumber("pagenum"))
            .Select(chapter => new MoodleArchiveDraftPost(chapter.Id, chapter.Get("content"), chapter.Get("contentformat"), null)
            {
                Title = chapter.Get("title"),
                Files = [.. rows.FindFiles("mod_book/chapter", chapter.Id)],
            }));

        posts.AddRange(Order([.. record.ChildrenOf(MoodleTables.LessonPages)])
            .Select(page => new MoodleArchiveDraftPost(page.Id, page.Get("contents"), page.Get("contentsformat"), null)
            {
                Title = page.Get("title"),
                Files = [.. rows.FindFiles("mod_lesson/page_contents", page.Id)],
            }));

        return new MoodleArchiveDraft(type, record.Get("name"), posts);
    }

    private static string DescribeIntro(MoodleRecord record)
        => string.IsNullOrWhiteSpace(MoodleQuestionMapper.Plain(record.Get("intro"))) && record.Get("intro")?.Contains("<img", StringComparison.OrdinalIgnoreCase) != true
            ? null
            : MoodleArchiveText.ToHtml(record.Get("intro"), record.Get("introformat"));

    private static string Link(string address)
        => string.IsNullOrWhiteSpace(address) ? null : $"<p><a href=\"{WebUtility.HtmlEncode(address)}\">{WebUtility.HtmlEncode(address)}</a></p>";

    // Each page of a lesson names the one after it.
    private static IEnumerable<MoodleRecord> Order(List<MoodleRecord> pages)
    {
        var byId = pages.ToDictionary(page => page.Id, StringComparer.Ordinal);
        var next = pages.Find(page => page.GetNumber("prevpageid") == 0);

        while (next is not null && byId.Remove(next.Id))
        {
            yield return next;

            byId.TryGetValue(next.Get("nextpageid") ?? string.Empty, out next);
        }

        foreach (var page in byId.Values.OrderBy(page => page.GetNumber("prevpageid")))
        {
            yield return page;
        }
    }
}
