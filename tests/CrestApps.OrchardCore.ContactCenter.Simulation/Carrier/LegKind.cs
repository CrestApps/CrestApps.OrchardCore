namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Who is at the far end of a leg.
/// </summary>
public enum LegKind
{
    /// <summary>A person the site called.</summary>
    Customer,

    /// <summary>A person who called the site.</summary>
    Caller,

    /// <summary>The soft phone of an agent.</summary>
    Agent,

    /// <summary>A telephone number a call was handed to.</summary>
    Transfer,
}
