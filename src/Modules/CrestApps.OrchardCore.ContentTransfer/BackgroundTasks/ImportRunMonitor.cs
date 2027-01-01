namespace CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;

/// <summary>
/// Tells the watchdog of an import run which row the run is working on and since when. The run writes it and the
/// watchdog reads it from another thread.
/// </summary>
internal sealed class ImportRunMonitor
{
    private readonly Lock _lock = new();
    private readonly TimeProvider _timeProvider;

    private int _rowIndex;
    private bool _isWholeBatch;
    private ImportRowRange _batch;
    private long _rowStartedTimestamp;

    public ImportRunMonitor(TimeProvider timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Gets the rows of the batch the run is working on, up to the last one it read from the file.
    /// </summary>
    public ImportRowRange Batch
    {
        get
        {
            lock (_lock)
            {
                return _batch;
            }
        }
    }

    /// <summary>
    /// Gets whether the run is working on the rows of its batch together, so none of them can be told to be the one it is on.
    /// </summary>
    public bool IsWholeBatch
    {
        get
        {
            lock (_lock)
            {
                return _isWholeBatch;
            }
        }
    }

    /// <summary>
    /// Marks a row as read from the file.
    /// </summary>
    /// <param name="rowIndex">The row.</param>
    /// <param name="startsBatch">Whether no other row waits to be imported with it.</param>
    public void ReadRow(int rowIndex, bool startsBatch)
    {
        lock (_lock)
        {
            _batch = new ImportRowRange(startsBatch ? rowIndex : _batch.First, rowIndex);
        }
    }

    /// <summary>
    /// Marks the start of the work on one row of the file, or on the rows of a batch together.
    /// </summary>
    /// <param name="rowIndex">The row, or the first row of the batch.</param>
    /// <param name="isWholeBatch">Whether the work is on every row of the batch.</param>
    public void BeginRow(int rowIndex, bool isWholeBatch = false)
    {
        lock (_lock)
        {
            _rowIndex = rowIndex;
            _isWholeBatch = isWholeBatch;
            _rowStartedTimestamp = _timeProvider.GetTimestamp();
        }
    }

    /// <summary>
    /// Marks the end of the work on the current row. Between rows the run waits on its own pacing, which is not a row
    /// that stopped responding.
    /// </summary>
    public void EndRow()
    {
        lock (_lock)
        {
            _rowIndex = 0;
        }
    }

    /// <summary>
    /// Gets the row the run is working on and how long it has been on it.
    /// </summary>
    /// <returns><see langword="false"/> when the run is between rows.</returns>
    public bool TryGetRowInFlight(out int rowIndex, out TimeSpan elapsed)
    {
        lock (_lock)
        {
            rowIndex = _rowIndex;
            elapsed = rowIndex > 0
                ? _timeProvider.GetElapsedTime(_rowStartedTimestamp)
                : TimeSpan.Zero;

            return rowIndex > 0;
        }
    }
}
