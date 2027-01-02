namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Something an agent does of their own accord.
/// </summary>
public enum AgentAction
{
    /// <summary>Takes a break.</summary>
    TakesBreak,

    /// <summary>Is back from a break.</summary>
    ComesBack,

    /// <summary>Signs out.</summary>
    SignsOut,

    /// <summary>Signs in again.</summary>
    SignsIn,

    /// <summary>Closes the laptop: no heartbeat, no phone.</summary>
    ClosesLaptop,

    /// <summary>Opens the laptop again.</summary>
    OpensLaptop,

    /// <summary>Loads the page again. The leg on the phone drops with it.</summary>
    ReloadsPage,

    /// <summary>Hangs up the call they are on.</summary>
    HangsUp,

    /// <summary>Lets the next offer ring without an answer.</summary>
    IgnoresNextOffer,

    /// <summary>Declines the next offer.</summary>
    DeclinesNextOffer,

    /// <summary>Clicks accept twice on the next offer.</summary>
    DoubleClicksNextOffer,

    /// <summary>Puts the call on hold, and takes it back a while later.</summary>
    HoldsCall,

    /// <summary>Sends the person they talk to on to another agent.</summary>
    TransfersToAgent,

    /// <summary>Sends the person they talk to back to the queue.</summary>
    TransfersToQueue,

    /// <summary>Sends the person they talk to on to a number outside.</summary>
    TransfersOutside,
}
