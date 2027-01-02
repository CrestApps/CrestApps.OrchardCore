namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A page of a list of versions.
/// </summary>
/// <typeparam name="T">The type of the versions.</typeparam>
/// <param name="Versions">The versions, newest first.</param>
/// <param name="TotalCount">How many there are in all.</param>
public sealed record ThemeVersionPage<T>(IReadOnlyList<T> Versions, int TotalCount);
