using CrestApps.OrchardCore.ContentTransfer;

namespace CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;

/// <summary>
/// The rows of a Moodle backup. Disposing it removes the extracted backup.
/// </summary>
internal sealed class MoodleImportReader : IContentTransferFileReader
{
    private readonly string _token;
    private readonly MoodleWorkspaces _workspaces;
    private readonly IReadOnlyList<string[]> _rows;

    public MoodleImportReader(string token, MoodleWorkspaces workspaces, IReadOnlyList<string[]> rows)
    {
        _token = token;
        _workspaces = workspaces;
        _rows = rows;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> GetColumnNames()
        => MoodleCourseRows.Columns;

    /// <inheritdoc />
    public int GetRowCount()
        => _rows.Count;

    /// <inheritdoc />
    public IEnumerable<string[]> ReadRows()
        => _rows;

    /// <inheritdoc />
    public void Dispose()
        => _workspaces.Remove(_token);
}
