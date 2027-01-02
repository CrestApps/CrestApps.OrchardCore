namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What happens when a person is called.
/// </summary>
public enum CustomerAnswer
{
    /// <summary>The person picks up.</summary>
    Person,

    /// <summary>An answering machine picks up.</summary>
    Machine,

    /// <summary>Nobody picks up.</summary>
    Nobody,

    /// <summary>The line is busy.</summary>
    Busy,

    /// <summary>The person presses decline.</summary>
    Declined,

    /// <summary>The number is not in service.</summary>
    NotInService,
}
