namespace CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;

/// <summary>
/// Rows of an imported file, by their number under the header.
/// </summary>
/// <param name="First">The first row; 0 when there are none.</param>
/// <param name="Last">The last row; 0 when there are none.</param>
internal readonly record struct ImportRowRange(int First, int Last);
