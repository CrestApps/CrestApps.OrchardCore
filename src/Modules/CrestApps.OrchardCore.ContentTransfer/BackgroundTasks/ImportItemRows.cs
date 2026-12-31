using System.Data;

namespace CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;

/// <summary>
/// The rows of a batch that carry the id of an item, by that id. When several name one item the last of them counts, and the
/// ones it replaced are kept too: when the batch is saved row by row they are saved in their turn, because the last one may
/// fail after the rows before it are done.
/// </summary>
internal sealed class ImportItemRows : Dictionary<string, KeyValuePair<int, DataRow>>
{
    private readonly List<KeyValuePair<string, KeyValuePair<int, DataRow>>> _replaced = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportItemRows"/> class.
    /// </summary>
    public ImportItemRows()
        : base(StringComparer.OrdinalIgnoreCase)
    {
    }

    /// <summary>
    /// Gets every row, the replaced ones first.
    /// </summary>
    public IEnumerable<KeyValuePair<string, KeyValuePair<int, DataRow>>> All
        => _replaced.Concat(this);

    /// <summary>
    /// Adds a row, which replaces an earlier one with the same id.
    /// </summary>
    /// <param name="contentItemId">The item's id.</param>
    /// <param name="rowIndex">The row's number.</param>
    /// <param name="row">The row.</param>
    public void Set(string contentItemId, int rowIndex, DataRow row)
    {
        if (TryGetValue(contentItemId, out var earlier))
        {
            _replaced.Add(new(contentItemId, earlier));
        }

        this[contentItemId] = new(rowIndex, row);
    }

    /// <summary>
    /// Removes every row.
    /// </summary>
    public new void Clear()
    {
        _replaced.Clear();
        base.Clear();
    }
}
