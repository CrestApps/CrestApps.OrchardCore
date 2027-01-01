using CrestApps.OrchardCore.ContentTransfer.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.FileStorage;

namespace CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;

/// <summary>
/// The file of an import, opened once for a whole run. A batch whose row could not be saved is rolled back and runs again in a
/// scope of its own, so the rows read since the last saved one are kept to be read again. Ending the run for each such row
/// opened the file again and read it from the start, which made a large file with many of them slow (#1800).
/// </summary>
internal sealed class ImportRunFile : IAsyncDisposable
{
    /// <summary>
    /// The most rows kept to be read again. Rows a filter skips never fill a batch, so a file of mostly skipped rows can read
    /// far past the last saved row; when more than these must be read again, the open file is read from its start.
    /// </summary>
    internal const int MaxKeptRows = 10_000;

    /// <summary>
    /// The most characters the kept rows hold together, for rows with long texts or many columns: about 20 MB.
    /// </summary>
    internal const int MaxKeptCharacters = 10_000_000;

    // What a cell takes besides its text, in characters: a text of its own and its place in the row.
    private const int CharactersPerCell = 16;

    private readonly IContentTransferFileStore _fileStore;
    private readonly IEnumerable<IContentTransferFileFormatProvider> _formatProviders;
    private readonly IEnumerable<IContentTransferFileReaderTransformer> _transformers;
    private readonly Dictionary<int, string[]> _kept = [];

    private Stream _stream;
    private IContentTransferFileReader _reader;
    private IEnumerator<string[]> _rows;
    private long _keptCharacters;
    private int _firstKept = 1;
    private int _lastRead;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportRunFile"/> class.
    /// </summary>
    /// <param name="fileStore">Where the file is stored.</param>
    /// <param name="formatProviders">The formats a file can have.</param>
    /// <param name="transformers">What reads another system's layout as a content type's columns.</param>
    /// <param name="deadlineUtc">When the run saves its progress and gives up its lock.</param>
    public ImportRunFile(
        IContentTransferFileStore fileStore,
        IEnumerable<IContentTransferFileFormatProvider> formatProviders,
        IEnumerable<IContentTransferFileReaderTransformer> transformers,
        DateTime deadlineUtc)
    {
        _fileStore = fileStore;
        _formatProviders = formatProviders;
        _transformers = transformers;
        DeadlineUtc = deadlineUtc;
    }

    /// <summary>
    /// Gets when the run saves its progress and gives up its lock, however many scopes it took.
    /// </summary>
    public DateTime DeadlineUtc { get; }

    /// <summary>
    /// Gets the names of the file's columns.
    /// </summary>
    public IReadOnlyList<string> ColumnNames { get; private set; }

    /// <summary>
    /// Gets the number of rows under the header.
    /// </summary>
    public int RowCount { get; private set; }

    /// <summary>
    /// Opens the file, unless the run opened it already.
    /// </summary>
    /// <param name="entry">The import.</param>
    /// <param name="fileInfo">The stored file.</param>
    /// <param name="contentTypeDefinition">
    /// The content type the file is imported as, or <see langword="null"/> for a target that is not a content type.
    /// </param>
    /// <param name="localizer">The localizer of the error for a format nothing reads.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task OpenAsync(
        ContentTransferEntry entry,
        IFileStoreEntry fileInfo,
        ContentTypeDefinition contentTypeDefinition,
        IStringLocalizer localizer,
        CancellationToken cancellationToken)
    {
        if (_reader is not null)
        {
            return;
        }

        _stream ??= await _fileStore.OpenSeekableReadStreamAsync(fileInfo, cancellationToken);

        // Two formats may share an extension when they import different content types, such as a package of
        // questions and another system's export, so the format is the one that imports this content type.
        var formatProvider = ContentImportRowTypes.ResolveImportFormat(_formatProviders, entry.StoredFileName, entry.ContentType)
            ?? throw new InvalidOperationException(localizer["Unsupported file format: {0}", Path.GetExtension(entry.StoredFileName)]);

        // Another system's layout, such as a store's product export, is read as the content type's columns.
        var reader = await ContentTransferFileReaders.TransformAsync(
            contentTypeDefinition is null ? [] : _transformers,
            () =>
            {
                _stream.Position = 0;

                return formatProvider.CreateReader(_stream);
            },
            contentTypeDefinition,
            cancellationToken);

        try
        {
            ColumnNames = reader.GetColumnNames();
            RowCount = reader.GetRowCount();
        }
        catch
        {
            reader.Dispose();

            throw;
        }

        _reader = reader;
    }

    /// <summary>
    /// Reads the rows after a row, with their numbers. They come from the rows kept, then from the file.
    /// </summary>
    /// <param name="row">The last row whose progress is saved, or zero.</param>
    /// <param name="cancellationToken">A token to stop reading.</param>
    public IEnumerable<KeyValuePair<int, string[]>> ReadAfter(int row, CancellationToken cancellationToken)
    {
        // Too many rows were read since the last saved one to keep them all, so the file is read from its start.
        if (_rows is null || row + 1 < _firstKept)
        {
            _rows?.Dispose();
            _rows = _reader.ReadRows().GetEnumerator();
            _lastRead = 0;
            Forget(firstKept: 1);
        }

        for (var next = row + 1; !cancellationToken.IsCancellationRequested; next++)
        {
            while (_lastRead < next)
            {
                if (cancellationToken.IsCancellationRequested || !_rows.MoveNext())
                {
                    yield break;
                }

                _lastRead++;

                var characters = CountCharacters(_rows.Current);

                if (_lastRead <= row || _kept.Count >= MaxKeptRows || _keptCharacters + characters > MaxKeptCharacters)
                {
                    Forget(firstKept: _lastRead);
                }

                _kept[_lastRead] = _rows.Current;
                _keptCharacters += characters;
            }

            yield return new KeyValuePair<int, string[]>(next, _kept[next]);
        }
    }

    /// <summary>
    /// Forgets the rows up to one whose progress is saved: no scope reads them again.
    /// </summary>
    /// <param name="row">The row.</param>
    public void Saved(int row)
    {
        for (; _firstKept <= row && _firstKept <= _lastRead; _firstKept++)
        {
            if (_kept.Remove(_firstKept, out var values))
            {
                _keptCharacters -= CountCharacters(values);
            }
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _rows?.Dispose();
        _reader?.Dispose();

        if (_stream is not null)
        {
            await _stream.DisposeAsync();
        }
    }

    private void Forget(int firstKept)
    {
        _kept.Clear();
        _keptCharacters = 0;
        _firstKept = firstKept;
    }

    private static long CountCharacters(string[] values)
        => values.Sum(value => (long)(value?.Length ?? 0) + CharactersPerCell);
}
