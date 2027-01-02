using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// The files of a commit, read from the object store, so no checkout of that commit is needed.
/// </summary>
internal sealed class GitSourceTree : ISourceTree
{
    private readonly GitRepository _repository;
    private readonly string _commit;

    /// <summary>
    /// Initializes a new instance of the <see cref="GitSourceTree"/> class.
    /// </summary>
    /// <param name="repository">The repository.</param>
    /// <param name="commit">The commit, branch or tag to read.</param>
    public GitSourceTree(
        GitRepository repository,
        string commit)
    {
        _repository = repository;
        _commit = commit;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> ListPaths()
    {
        return _repository.Run("ls-tree", "-r", "-z", "--name-only", _commit, "src", "tests")
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <inheritdoc/>
    public IEnumerable<SourceFile> Read(IEnumerable<string> paths)
    {
        var requested = paths.ToList();
        var output = _repository.Run(requested.Select(path => $"{_commit}:{path}"), ["cat-file", "--batch"]);
        var position = 0;

        foreach (var path in requested)
        {
            // Each object is "<id> blob <size>\n<content>\n".
            var endOfHeader = Array.IndexOf(output, (byte)'\n', position);
            var header = Encoding.UTF8.GetString(output, position, endOfHeader - position);
            var fields = header.Split(' ');

            if (fields.Length != 3 || !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var size))
            {
                throw new InvalidOperationException($"git can't read '{path}' of '{_commit}': {header}");
            }

            yield return new SourceFile(path, Encoding.UTF8.GetString(output, endOfHeader + 1, size).TrimStart('\uFEFF'));

            position = endOfHeader + size + 2;
        }
    }
}
