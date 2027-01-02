namespace CrestApps.OrchardCore.Omnichannel.Core.Models;

/// <summary>
/// Whether a person asked not to be contacted any more.
/// </summary>
public enum StopRequestKind
{
    /// <summary>
    /// They didn't.
    /// </summary>
    None,

    /// <summary>
    /// They may have: a person has to read it, and no machine contacts them until then.
    /// </summary>
    Unclear,

    /// <summary>
    /// They did.
    /// </summary>
    Stop,
}
