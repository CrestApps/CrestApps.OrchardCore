namespace CrestApps.OrchardCore.Projects.Core.Indexes;

/// <summary>
/// Helpers of the project indexes.
/// </summary>
internal static class ProjectIndexing
{
    public static string Cut(string value, int length)
        => value is { Length: > 0 } && value.Length > length ? value[..length] : value;
}
