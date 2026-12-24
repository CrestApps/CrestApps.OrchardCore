namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// A return or notice of change that was received, applied or reviewed.
/// </summary>
public sealed class AchReturnItemChange
{
    /// <summary>
    /// Gets or sets the return or notice, as saved.
    /// </summary>
    public AchReturnItem Item { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it was just received, as opposed to applied or reviewed later.
    /// </summary>
    public bool IsNew { get; set; }

    /// <summary>
    /// Gets or sets who did it.
    /// </summary>
    public string Actor { get; set; }

    /// <summary>
    /// Gets or sets their user id.
    /// </summary>
    public string ActorId { get; set; }
}
