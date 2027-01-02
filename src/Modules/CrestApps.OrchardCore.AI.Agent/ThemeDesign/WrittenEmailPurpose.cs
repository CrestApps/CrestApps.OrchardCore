namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// What a sentence says an e-mail address is for.
/// </summary>
internal enum WrittenEmailPurpose
{
    /// <summary>
    /// Nothing says that it is for something else than visitors.
    /// </summary>
    Visitors,

    /// <summary>
    /// The sentence is about messages too and doesn't say that they go to this address.
    /// </summary>
    Unclear,

    /// <summary>
    /// Messages go to it, or it is said to be private.
    /// </summary>
    Messages,
}
