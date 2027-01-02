namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// What a do-not-call list says about a number.
/// </summary>
public enum DoNotCallListState
{
    /// <summary>
    /// The number is not on the list.
    /// </summary>
    NotListed,

    /// <summary>
    /// The number is on the list.
    /// </summary>
    Listed,

    /// <summary>
    /// The list couldn't be asked now.
    /// </summary>
    CouldNotCheck,

    /// <summary>
    /// The list can't answer for this number, such as an area code the site has no subscription for.
    /// </summary>
    NotCovered,

    /// <summary>
    /// The site has no account with the registry.
    /// </summary>
    NotSetUp,
}
