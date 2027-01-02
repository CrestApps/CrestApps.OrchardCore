using System.Globalization;
using System.Net;
using System.Text;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Reads the entries of databases, each as a list of its fields.
/// </summary>
internal sealed class MoodleDatabaseArchiveReader : IMoodleArchiveReader
{
    private const string FormatHtml = "1";

    /// <inheritdoc />
    public string Kind => MoodleTables.DatabaseRecords;

    /// <inheritdoc />
    public bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(Kind) && source.Tables.Contains(MoodleTables.DatabaseContents);

    /// <inheritdoc />
    public IAsyncEnumerable<MoodleRecord> ReadAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
        => source.ReadWithChildrenAsync(Kind, [(MoodleTables.DatabaseContents, "recordid")], cancellationToken);

    /// <inheritdoc />
    public MoodleArchiveDraft Build(MoodleRecord record, MoodleArchiveRows rows)
    {
        var contents = record.ChildrenOf(MoodleTables.DatabaseContents)
            .Select(content => (Content: content, Field: rows.FindField(content.Get("fieldid"))))
            .OrderBy(pair => pair.Content.GetNumber("fieldid"))
            .ToList();
        var html = new StringBuilder("<dl>");

        foreach (var (content, field) in contents)
        {
            if (Describe(content, field?.Get("type")) is { Length: > 0 } value)
            {
                html.Append("<dt>").Append(WebUtility.HtmlEncode(field?.Get("name"))).Append("</dt><dd>").Append(value).Append("</dd>");
            }
        }

        return new MoodleArchiveDraft(MoodleArchiveKinds.Database, GetTitle(contents),
        [
            new MoodleArchiveDraftPost(record.Id, html.Append("</dl>").ToString(), FormatHtml, record.GetTimeUtc("timecreated"))
            {
                PersonId = record.Get("userid"),
                Files = [.. contents.SelectMany(pair => rows.FindFiles("mod_data/content", pair.Content.Id)).Where(file => !file.Get("filename").StartsWith("thumb_", StringComparison.Ordinal))],
            },
            .. rows.FindComments("database_entry", record.Id),
        ]);
    }

    // The first short text says best what the entry is about.
    private static string GetTitle(List<(MoodleRecord Content, MoodleRecord Field)> contents)
        => contents
            .OrderBy(pair => pair.Field?.Get("type") == "text" ? 0 : 1)
            .Select(pair => MoodleQuestionMapper.Plain(pair.Content.Get("content")))
            .FirstOrDefault(text => text.Length is > 0 and <= 255);

    private static string Describe(MoodleRecord content, string type)
    {
        var value = content.Get("content");

        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return type switch
        {
            "textarea" => MoodleArchiveText.ToHtml(value, content.Get("content1")),
            // The files are listed with the entry.
            "file" or "picture" => WebUtility.HtmlEncode(value),
            "checkbox" or "multimenu" => WebUtility.HtmlEncode(string.Join(", ", value.Split("##", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))),
            "url" => $"<a href=\"{WebUtility.HtmlEncode(value)}\">{WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(content.Get("content1")) ? value : content.Get("content1"))}</a>",
            "latlong" => WebUtility.HtmlEncode($"{value}, {content.Get("content1")}"),
            "date" when content.GetTimeUtc("content") is { } day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            _ => WebUtility.HtmlEncode(value),
        };
    }
}
