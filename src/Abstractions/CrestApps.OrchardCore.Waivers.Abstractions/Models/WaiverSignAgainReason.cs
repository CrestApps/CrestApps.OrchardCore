namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// Why a person must sign a waiver document again.
/// </summary>
public enum WaiverSignAgainReason
{
    /// <summary>
    /// No reason: the person does not need to sign again.
    /// </summary>
    None,

    /// <summary>
    /// The re-sign interval passed since they signed.
    /// </summary>
    IntervalPassed,

    /// <summary>
    /// A newer version asks everyone who signed an earlier one to sign again.
    /// </summary>
    NewVersion,
}
