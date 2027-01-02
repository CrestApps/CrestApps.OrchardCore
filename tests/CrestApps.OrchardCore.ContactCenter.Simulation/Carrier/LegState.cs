namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Where a leg is at the carrier. It only moves down this list.
/// </summary>
public enum LegState
{
    /// <summary>The carrier took the request.</summary>
    Initiated,

    /// <summary>The far end rings.</summary>
    Ringing,

    /// <summary>Somebody or something answered.</summary>
    Answered,

    /// <summary>The leg is over.</summary>
    Ended,
}
