namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// The ways a waiver document may be signed. The values are stored, so they never change.
/// </summary>
[Flags]
public enum WaiverSignatureMethods
{
    /// <summary>
    /// None.
    /// </summary>
    None = 0,

    /// <summary>
    /// The signer types their full name.
    /// </summary>
    Typed = 1,

    /// <summary>
    /// The signer draws their signature with a finger, a pen or the mouse.
    /// </summary>
    Drawn = 2,

    /// <summary>
    /// The signer ticks a box to say that they agree.
    /// </summary>
    Click = 4,

    /// <summary>
    /// Every way.
    /// </summary>
    All = Typed | Drawn | Click,
}
