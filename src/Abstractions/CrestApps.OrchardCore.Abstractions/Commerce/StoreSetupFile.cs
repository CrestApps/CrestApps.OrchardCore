namespace CrestApps.OrchardCore.Commerce;

/// <summary>
/// A file a person chose in a <c>file</c> field of a setup step's quick action.
/// </summary>
public sealed class StoreSetupFile
{
    private readonly Func<Stream> _open;

    /// <summary>
    /// Initializes a new instance of the <see cref="StoreSetupFile"/> class.
    /// </summary>
    /// <param name="fileName">The name the file was uploaded with. It is never a path to write to.</param>
    /// <param name="length">The file's size in bytes.</param>
    /// <param name="open">Opens the file's content.</param>
    public StoreSetupFile(string fileName, long length, Func<Stream> open)
    {
        ArgumentNullException.ThrowIfNull(open);

        FileName = Path.GetFileName(fileName ?? string.Empty);
        Length = length;
        _open = open;
    }

    /// <summary>
    /// Gets the name the file was uploaded with, without a folder.
    /// </summary>
    public string FileName { get; }

    /// <summary>
    /// Gets the file's size in bytes.
    /// </summary>
    public long Length { get; }

    /// <summary>
    /// Opens the file's content. The caller disposes it.
    /// </summary>
    /// <returns>The content.</returns>
    public Stream OpenReadStream() => _open();
}
