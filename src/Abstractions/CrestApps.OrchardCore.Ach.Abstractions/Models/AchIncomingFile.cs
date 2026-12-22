namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// A file the originating bank sent back, such as a return file.
/// </summary>
public sealed class AchIncomingFile
{
    /// <summary>
    /// Gets or sets the key the transport knows the file by, such as its path at the bank, which it needs to recognize
    /// the file when it is acknowledged.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the file name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets the file's bytes, ASCII.
    /// </summary>
    public byte[] Content { get; set; }
}
