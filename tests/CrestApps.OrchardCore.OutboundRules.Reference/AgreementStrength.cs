namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// How somebody agreed, weakest first.
/// </summary>
public enum AgreementStrength
{
    /// <summary>By buying or asking something.</summary>
    Implied,

    /// <summary>By saying so.</summary>
    Said,

    /// <summary>In writing, with a signature.</summary>
    Signed,
}
