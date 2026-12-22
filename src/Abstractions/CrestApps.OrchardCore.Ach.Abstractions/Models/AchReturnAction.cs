namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// What the originator does about a returned entry.
/// </summary>
public enum AchReturnAction
{
    /// <summary>
    /// Nothing the code calls for: record the return and look at it.
    /// </summary>
    Other,

    /// <summary>
    /// Present the entry again, at most <see cref="AchReturnClassification.MaxRepresentments"/> times (R01, R09).
    /// </summary>
    Retry,

    /// <summary>
    /// The account can't be used: ask the receiver for another one (R02, R03, R04).
    /// </summary>
    AccountUnusable,

    /// <summary>
    /// The receiver did not authorize the entry or took the authorization back: revoke the authorization, tell the
    /// receiver, stop automatic payments and flag the account for review (R05, R07, R10, R11, R29).
    /// </summary>
    AuthorizationRevoked,
}
