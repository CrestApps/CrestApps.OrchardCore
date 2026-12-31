namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A page of a list.
/// </summary>
/// <typeparam name="T">The type of the entries.</typeparam>
/// <param name="Entries">The entries of the page.</param>
/// <param name="TotalCount">How many there are in all.</param>
public sealed record ThemeListPage<T>(IReadOnlyList<T> Entries, int TotalCount);
