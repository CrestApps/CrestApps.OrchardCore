namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// What became of an alert event.
/// </summary>
public enum RmmAlertOutcome
{
    /// <summary>A new alert opened a ticket.</summary>
    Created,

    /// <summary>The alert was already open: it counts another occurrence.</summary>
    Repeated,

    /// <summary>The alert cleared (and its ticket was solved when the connection says so).</summary>
    Cleared,

    /// <summary>Nothing was done: the connection is off, or a clear came for no open alert.</summary>
    Ignored,

    /// <summary>The ticket could not be opened.</summary>
    Failed,
}
