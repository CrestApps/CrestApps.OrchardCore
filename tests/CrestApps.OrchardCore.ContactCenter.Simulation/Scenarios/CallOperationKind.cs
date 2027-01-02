namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What happens in a run from outside.
/// </summary>
public enum CallOperationKind
{
    /// <summary>A record is loaded into the campaign, to be called.</summary>
    Record,

    /// <summary>A person calls the site.</summary>
    CallIn,

    /// <summary>An agent does something.</summary>
    Agent,

    /// <summary>The carrier is down for a while.</summary>
    Outage,

    /// <summary>A person says that they don't want to be called any more.</summary>
    Stops,
}
