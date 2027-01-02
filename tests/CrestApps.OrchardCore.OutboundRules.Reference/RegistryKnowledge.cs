namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// What is known of a number in the national registry of its country.
/// </summary>
public enum RegistryKnowledge
{
    /// <summary>It was looked up, and isn't there.</summary>
    NotThere,

    /// <summary>It is there.</summary>
    There,

    /// <summary>Nobody can look it up: the site has no registry.</summary>
    NeverAsked,

    /// <summary>It could not be looked up now.</summary>
    DidNotAnswer,
}
