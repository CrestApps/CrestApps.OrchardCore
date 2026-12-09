using CrestApps.OrchardCore.DncRegistry.Models;

namespace CrestApps.OrchardCore.DncRegistry.Services;

/// <summary>
/// Reads a local do-not-call list import's rejected rows: the row number, the row's text from the stored upload while
/// it is kept, and why the row was rejected. The page's Download Errors action and the
/// <c>getLocalDncListImportErrors</c> AI tool both read them here.
/// </summary>
public sealed class LocalDncListRejectedRows
{
    private readonly ILocalDncFileStore _fileStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalDncListRejectedRows"/> class.
    /// </summary>
    /// <param name="fileStore">The store that keeps the uploaded list files.</param>
    public LocalDncListRejectedRows(ILocalDncFileStore fileStore)
    {
        _fileStore = fileStore;
    }

    /// <summary>
    /// Reads a page of the list's rejected rows, ordered by row number.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="skip">How many rejected rows to skip.</param>
    /// <param name="take">How many rejected rows to return at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The rows of the page, and whether their values were read from the stored upload. A row's value is
    /// <see langword="null"/> when the upload is no longer kept.
    /// </returns>
    public async Task<(IReadOnlyList<LocalDncRejectedRow> Rows, bool HasValues)> ReadAsync(
        LocalDncList list,
        int skip = 0,
        int take = int.MaxValue,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);

        if (list.ErrorMessages is null || list.ErrorMessages.Count == 0 || take <= 0)
        {
            return ([], false);
        }

        var page = list.ErrorMessages
            .OrderBy(error => error.Key)
            .Skip(Math.Max(0, skip))
            .Take(take)
            .ToList();

        if (page.Count == 0)
        {
            return ([], false);
        }

        var values = await ReadLinesAsync(list, page.Select(error => error.Key).ToHashSet(), page[^1].Key, cancellationToken);

        var rows = page
            .Select(error => new LocalDncRejectedRow(
                error.Key,
                values is not null && values.TryGetValue(error.Key, out var value) ? value : null,
                error.Value))
            .ToList();

        return (rows, values is not null);
    }

    private async Task<Dictionary<int, string>> ReadLinesAsync(LocalDncList list, HashSet<int> rowNumbers, int lastRow, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(list.StoredFileName))
        {
            return null;
        }

        var fileInfo = await _fileStore.GetFileInfoAsync(list.StoredFileName);

        if (fileInfo is null || fileInfo.Length <= 0)
        {
            return null;
        }

        var values = new Dictionary<int, string>();

        await using var stream = await _fileStore.GetFileStreamAsync(fileInfo);
        using var reader = new StreamReader(stream);
        var rowIndex = 0;

        while (rowIndex < lastRow && await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            rowIndex++;

            if (rowNumbers.Contains(rowIndex))
            {
                values[rowIndex] = line.Trim();
            }
        }

        return values;
    }
}

/// <summary>
/// One rejected row of a local do-not-call list import.
/// </summary>
/// <param name="Row">The row number in the uploaded file, from 1.</param>
/// <param name="Value">The row's text from the stored upload, or <see langword="null"/> when the upload is no longer kept.</param>
/// <param name="Reason">Why the row was rejected.</param>
public sealed record LocalDncRejectedRow(int Row, string Value, string Reason);
