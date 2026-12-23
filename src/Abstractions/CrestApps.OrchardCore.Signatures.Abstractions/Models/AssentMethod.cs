namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// How a person gave their assent. A set of them says which ways a signature request allows.
/// </summary>
[Flags]
public enum AssentMethod
{
    /// <summary>
    /// No way.
    /// </summary>
    None = 0,

    /// <summary>
    /// The person typed their full name.
    /// </summary>
    Typed = 1,

    /// <summary>
    /// The person drew their signature with a finger, a pen or the mouse.
    /// </summary>
    Drawn = 2,

    /// <summary>
    /// The person checked that they agree and clicked a button.
    /// </summary>
    Click = 4,

    /// <summary>
    /// A staff member recorded that the person agreed somewhere else, such as on the phone or on paper. Never a way a
    /// signing page offers, so it is not part of <see cref="All"/>.
    /// </summary>
    Recorded = 8,

    /// <summary>
    /// Every way a person can sign on a signing page.
    /// </summary>
    All = Typed | Drawn | Click,
}
