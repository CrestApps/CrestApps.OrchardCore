using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Reads the pages of wikis as they were last saved, without their earlier versions.
/// </summary>
internal sealed partial class MoodleWikiArchiveReader : IMoodleArchiveReader
{
    private const string FormatHtml = "1";

    /// <inheritdoc />
    public string Kind => MoodleTables.WikiPages;

    /// <inheritdoc />
    public bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(Kind);

    /// <inheritdoc />
    public IAsyncEnumerable<MoodleRecord> ReadAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
        => source.ReadAsync(Kind, cancellationToken);

    /// <inheritdoc />
    public MoodleArchiveDraft Build(MoodleRecord record, MoodleArchiveRows rows)
    {
        // Moodle keeps the page as it showed it, where its files have the address of the site.
        var html = FileAddressPattern().Replace(record.Get("cachedcontent") ?? string.Empty, MoodleFiles.PluginFile + "/");

        return new MoodleArchiveDraft(MoodleArchiveKinds.Wiki, record.Get("title"),
        [
            new MoodleArchiveDraftPost(record.Id, html, FormatHtml, record.GetTimeUtc("timemodified"))
            {
                PersonId = record.Get("userid"),
                // All pages of a wiki share their files, so only those that are on the page are kept with it.
                Files = [.. rows.FindFiles("mod_wiki/attachments", record.Get("subwikiid")).Where(file => MoodleFiles.Names(html, MoodleArchiveFileRows.ToFile(file)))],
            },
            .. rows.FindComments("wiki_page", record.Id),
        ]);
    }

    [GeneratedRegex(@"https?://[^""'\s<>]*/pluginfile\.php/\d+/mod_wiki/attachments/\d+/", RegexOptions.IgnoreCase)]
    private static partial Regex FileAddressPattern();
}
