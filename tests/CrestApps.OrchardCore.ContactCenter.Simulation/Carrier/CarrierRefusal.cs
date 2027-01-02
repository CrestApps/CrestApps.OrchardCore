namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Why the carrier refuses a request.
/// </summary>
public enum CarrierRefusal
{
    /// <summary>
    /// For a reason nobody can do anything about.
    /// </summary>
    Other,

    /// <summary>
    /// The call is over, or there never was one.
    /// </summary>
    CallOver,

    /// <summary>
    /// The call isn't answered yet.
    /// </summary>
    NotAnswered,
}
