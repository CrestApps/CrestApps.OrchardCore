namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// Who the signer is to the person a waiver is signed for. The values are stored, so they never change.
/// </summary>
public enum WaiverSignerRelationship
{
    /// <summary>
    /// The signer signs for themself.
    /// </summary>
    Self = 0,

    /// <summary>
    /// The signer is a parent of the person.
    /// </summary>
    Parent = 1,

    /// <summary>
    /// The signer is the person's legal guardian.
    /// </summary>
    LegalGuardian = 2,

    /// <summary>
    /// The signer may sign for the person another way, such as a caregiver with power of attorney.
    /// </summary>
    Other = 3,
}
