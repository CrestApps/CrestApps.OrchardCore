using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Compares one kind of content with what the archive has of it.
/// </summary>
internal sealed class MoodleArchiveChecker : MoodleRecordChecker
{
    private const int LongestText = 80;

    private readonly IMoodleArchiveReader _reader;
    private readonly IMoodleArchiveStore _store;
    private readonly MoodleArchiveBuilder _builder;
    private readonly MoodleStoredFiles _files;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchiveChecker"/> class.
    /// </summary>
    /// <param name="reader">Reads the content.</param>
    /// <param name="store">The archive.</param>
    /// <param name="builder">Makes the items.</param>
    /// <param name="files">Hashes the files that are here.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleArchiveChecker(
        IMoodleArchiveReader reader,
        IMoodleArchiveStore store,
        MoodleArchiveBuilder builder,
        MoodleStoredFiles files,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _reader = reader;
        _store = store;
        _builder = builder;
        _files = files;
    }

    /// <inheritdoc />
    public override string Kind => _reader.Kind;

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.Archive;

    /// <inheritdoc />
    public override bool CanRead(IMoodleRecordSource source)
        => _reader.CanRead(source);

    /// <inheritdoc />
    public override IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => _reader.ReadAsync(context.Source, cancellationToken);

    /// <inheritdoc />
    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        var rows = await MoodleArchiveRows.GetAsync(context.Source);

        foreach (var check in checks)
        {
            if (await _store.FindByIdAsync(check.Target.Id, cancellationToken) is not { } item)
            {
                check.Miss();

                continue;
            }

            var draft = _reader.Build(check.Record, rows);

            check.Comparison
                .Text(MoodleComparedFields.Title, draft.Title, item.Title)
                .Text(MoodleComparedFields.Text, Shorten(draft.Posts.Select(_builder.ToHtml)), Shorten(item.Posts.Select(post => post.Html)))
                .Text(
                    MoodleComparedFields.File,
                    Join(draft.Posts.SelectMany(post => post.Files).Select(file => file.Get("contenthash"))),
                    Join(await _files.HashArchiveItemAsync(item, cancellationToken)));
            check.Settle();
        }
    }

    private static string Join(IEnumerable<string> hashes)
        => string.Join(", ", hashes.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase));

    // A long text shows its beginning, and a mark that differs when the rest does.
    private static string Shorten(IEnumerable<string> texts)
    {
        var text = string.Join(' ', texts.Select(MoodleQuestionMapper.Plain).Where(text => text.Length > 0));

        return text.Length <= LongestText ? text : $"{text[..LongestText]}… ({MoodleHash.Of(text)[..8]})";
    }
}
