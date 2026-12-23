namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// A Nacha file to send to the originating bank.
/// </summary>
public sealed class AchOutgoingFile
{
    /// <summary>
    /// Gets or sets the file name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets the file's bytes, ASCII.
    /// </summary>
    public byte[] Content { get; set; }

    /// <summary>
    /// Gets or sets the key the caller knows the file by, such as a batch id.
    /// </summary>
    public string Key { get; set; }
}
