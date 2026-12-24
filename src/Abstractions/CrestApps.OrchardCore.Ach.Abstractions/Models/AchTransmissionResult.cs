namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// What a transport did with a file.
/// </summary>
public sealed class AchTransmissionResult
{
    /// <summary>
    /// Gets or sets where the file stands.
    /// </summary>
    public AchTransmissionStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the reference the bank or the transport gave the file, or <see langword="null"/>.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets why the file could not be sent.
    /// </summary>
    public IList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets a value indicating whether the transport took the file.
    /// </summary>
    public bool Succeeded
        => Status != AchTransmissionStatus.Failed;
}
