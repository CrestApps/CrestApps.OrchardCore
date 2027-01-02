namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// Why a consent couldn't be recorded.
/// </summary>
public enum ConsentGrantProblem
{
    /// <summary>
    /// The channel is missing or unknown.
    /// </summary>
    Channel,

    /// <summary>
    /// The address is missing or can't be one of the channel.
    /// </summary>
    Address,

    /// <summary>
    /// No purpose is given.
    /// </summary>
    Purpose,

    /// <summary>
    /// A consent that was given has no wording.
    /// </summary>
    Wording,

    /// <summary>
    /// The day it was given is missing.
    /// </summary>
    Given,

    /// <summary>
    /// The day it was given is still to come.
    /// </summary>
    GivenInTheFuture,

    /// <summary>
    /// How it was given is missing.
    /// </summary>
    Method,

    /// <summary>
    /// An implied consent has no basis.
    /// </summary>
    Basis,

    /// <summary>
    /// An implied consent has no end, and nothing says how long its basis lasts.
    /// </summary>
    End,

    /// <summary>
    /// It ends before it was given.
    /// </summary>
    EndsBeforeGiven,
}
