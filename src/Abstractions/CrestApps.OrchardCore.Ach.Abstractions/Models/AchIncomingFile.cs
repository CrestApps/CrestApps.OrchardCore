namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// A file the originating bank sent back, such as a return file.
/// </summary>
public sealed class AchIncomingFile
{
    /// <summary>
    /// Gets or sets the file name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets the file's bytes, ASCII.
    /// </summary>
    public byte[] Content { get; set; }
}
