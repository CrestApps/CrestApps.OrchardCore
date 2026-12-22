namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// Something that happened to a bank file.
/// </summary>
public sealed class AchFileChange
{
    /// <summary>
    /// Gets or sets the file, as saved.
    /// </summary>
    public AchOriginatedFile File { get; set; }

    /// <summary>
    /// Gets or sets what happened.
    /// </summary>
    public AchFileChangeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the person or pipeline that did it.
    /// </summary>
    public string Actor { get; set; }

    /// <summary>
    /// Gets or sets the person's user id.
    /// </summary>
    public string ActorId { get; set; }
}
