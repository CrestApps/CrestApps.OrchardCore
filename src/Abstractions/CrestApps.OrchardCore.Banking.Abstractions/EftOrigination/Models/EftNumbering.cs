namespace CrestApps.OrchardCore.Banking.EftOrigination.Models;

/// <summary>
/// How a format numbers its files.
/// </summary>
/// <param name="Series">What shares one series of numbers, such as the originator ID and the data centre.</param>
/// <param name="First">The number of the first file.</param>
/// <param name="Max">The largest number. The one after it is 1.</param>
public sealed record EftNumbering(string Series, int First, int Max);
