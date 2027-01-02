namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// The files of one side.
/// </summary>
internal interface ISourceTree
{
    /// <summary>
    /// Lists the paths of every file under the source and test folders.
    /// </summary>
    IReadOnlyCollection<string> ListPaths();

    /// <summary>
    /// Reads files.
    /// </summary>
    /// <param name="paths">The paths to read, as <see cref="ListPaths"/> gives them.</param>
    IEnumerable<SourceFile> Read(IEnumerable<string> paths);
}
