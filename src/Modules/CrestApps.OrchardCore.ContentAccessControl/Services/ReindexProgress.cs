using System.Globalization;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Where the indexing of content items got to, as the resumable steps keep it between their runs.
/// </summary>
/// <param name="LastId">The last document indexed, or zero.</param>
/// <param name="FailedRuns">How many runs in a row could not index an item of the batch after it.</param>
internal readonly record struct ReindexProgress(long LastId, int FailedRuns = 0)
{
    private const char Separator = '|';

    /// <summary>
    /// Reads the kept text: a document id, with the failed runs after it when there are any.
    /// </summary>
    /// <param name="text">The text, or <see langword="null"/> to start from the first item.</param>
    public static ReindexProgress Parse(string text)
    {
        var parts = (text ?? string.Empty).Split(Separator);

        return new ReindexProgress(
            long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var lastId) ? lastId : 0,
            parts.Length > 1 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var failedRuns) ? failedRuns : 0);
    }

    /// <inheritdoc/>
    public override string ToString()
        => FailedRuns == 0
            ? LastId.ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{LastId}{Separator}{FailedRuns}");
}
