using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Reads the entries of glossaries.
/// </summary>
internal sealed class MoodleGlossaryArchiveReader : IMoodleArchiveReader
{
    /// <inheritdoc />
    public string Kind => MoodleTables.GlossaryEntries;

    /// <inheritdoc />
    public bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(Kind);

    /// <inheritdoc />
    public IAsyncEnumerable<MoodleRecord> ReadAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
        => source.ReadAsync(Kind, cancellationToken);

    /// <inheritdoc />
    public MoodleArchiveDraft Build(MoodleRecord record, MoodleArchiveRows rows)
        => new(MoodleArchiveKinds.Glossary, record.Get("concept"),
        [
            new MoodleArchiveDraftPost(record.Id, record.Get("definition"), record.Get("definitionformat"), record.GetTimeUtc("timecreated"))
            {
                PersonId = record.Get("userid"),
                Files = [.. rows.FindFiles("mod_glossary/entry", record.Id), .. rows.FindFiles("mod_glossary/attachment", record.Id)],
            },
            .. rows.FindComments("glossary_entry", record.Id),
        ]);
}
