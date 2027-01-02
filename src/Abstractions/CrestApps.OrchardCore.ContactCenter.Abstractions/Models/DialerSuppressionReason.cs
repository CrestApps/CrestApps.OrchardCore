namespace CrestApps.OrchardCore.ContactCenter.Models;

/// <summary>
/// Identifies why the outbound dialer compliance gate suppressed a dialing attempt.
/// </summary>
public enum DialerSuppressionReason
{
    /// <summary>
    /// The attempt is eligible and was not suppressed.
    /// </summary>
    None,

    /// <summary>
    /// The activity has no preferred destination to dial.
    /// </summary>
    NoDestination,

    /// <summary>
    /// The activity already reached the configured maximum number of attempts.
    /// </summary>
    MaxAttemptsReached,

    /// <summary>
    /// A previous attempt is still within the configured retry cool-down window.
    /// </summary>
    RetryCoolDown,

    /// <summary>
    /// The contact opted out of phone calls through its communication preferences.
    /// </summary>
    DoNotCall,

    /// <summary>
    /// The destination is listed on a national do-not-call registry.
    /// </summary>
    NationalDoNotCallRegistry,

    /// <summary>
    /// The contact's local time is outside the configured calling window.
    /// </summary>
    OutsideCallingWindow,

    /// <summary>
    /// The dialer profile's rolling abandonment rate reached or exceeded its configured cap, or the
    /// abandonment statistics required to prove compliance were unavailable.
    /// </summary>
    AbandonmentRateExceeded,

    /// <summary>
    /// A compliance check could not be completed, so the attempt was not permitted. This is distinct from a
    /// check that completed and cleared the destination: a registry that is unreachable has reported nothing,
    /// and dialing on the strength of nothing is what this reason exists to prevent. The suppression is not
    /// terminal, because the destination has not been shown to be unreachable — only unverified right now.
    /// </summary>
    ComplianceScreeningUnavailable,

    /// <summary>
    /// The destination is known not to be in service: an earlier call found it unallocated, disconnected or invalid,
    /// a number lookup reported it, or somebody marked it. Dialing it again cannot reach anybody.
    /// </summary>
    NumberNotInService,

    /// <summary>
    /// No stored consent covers the call, or the one there is ended, or the number belongs to somebody else now.
    /// </summary>
    ConsentMissing,

    /// <summary>
    /// The calling rules of the person's place are missing, out of date or not confirmed by the site.
    /// </summary>
    CallingRulesNotConfirmed,

    /// <summary>
    /// The person was contacted as often as the law or the site allows for now.
    /// </summary>
    ContactedTooOften,

    /// <summary>
    /// The number the person would see is not one the site may show.
    /// </summary>
    CallerIdNotAllowed,

    /// <summary>
    /// The site does not allow calls to this destination.
    /// </summary>
    DestinationNotAllowed,

    /// <summary>
    /// The person asked for the call too long ago, or for another number, so it is no longer a call they asked for.
    /// </summary>
    CallbackExpired,

    /// <summary>
    /// The person may have asked not to be contacted again, and nobody has looked at it yet.
    /// </summary>
    PossibleStopRequest,
}
