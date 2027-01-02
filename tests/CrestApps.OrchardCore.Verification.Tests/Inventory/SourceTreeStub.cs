using CrestApps.OrchardCore.Verification.Inventory;

namespace CrestApps.OrchardCore.Verification.Tests.Inventory;

/// <summary>
/// A side made of a few files.
/// </summary>
internal sealed class SourceTreeStub : ISourceTree
{
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);

    /// <summary>
    /// Adds a file.
    /// </summary>
    /// <param name="path">The path from the repository root.</param>
    /// <param name="text">The content.</param>
    public SourceTreeStub With(
        string path,
        string text)
    {
        _files[path] = text;

        return this;
    }

    /// <summary>
    /// Adds a module with one feature, named like the module.
    /// </summary>
    /// <param name="name">The name after <c>CrestApps.OrchardCore.</c>.</param>
    public SourceTreeStub WithModule(string name)
    {
        return With($"src/Modules/CrestApps.OrchardCore.{name}/Manifest.cs", $"[assembly: Module(Name = \"{name}\")]");
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> ListPaths()
    {
        return _files.Keys;
    }

    /// <inheritdoc/>
    public IEnumerable<SourceFile> Read(IEnumerable<string> paths)
    {
        return paths.Select(path => new SourceFile(path, _files[path]));
    }
}
