namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// A page of records from the projects API.
/// </summary>
/// <typeparam name="T">The record.</typeparam>
/// <param name="Items">The records.</param>
/// <param name="Total">How many match in all.</param>
/// <param name="Skip">How many were skipped.</param>
/// <param name="Take">How many were asked for.</param>
public sealed record ProjectApiPage<T>(IReadOnlyList<T> Items, int Total, int Skip, int Take);
