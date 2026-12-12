namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// Where a person stands with a waiver document.
/// </summary>
public enum WaiverStandingState
{
    /// <summary>
    /// The person has never signed it, or every signature was withdrawn.
    /// </summary>
    NotSigned,

    /// <summary>
    /// The person signed it, but must sign again: the re-sign interval passed, or a new version asks everyone to sign
    /// again.
    /// </summary>
    SignAgain,

    /// <summary>
    /// The person's signature counts.
    /// </summary>
    Signed,
}
