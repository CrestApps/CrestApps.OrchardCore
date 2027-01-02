namespace CrestApps.OrchardCore.Integrations.Rmm.Models;

/// <summary>
/// Whether an alert is still raised.
/// </summary>
public enum RmmAlertStatus
{
    /// <summary>The alert is raised.</summary>
    Open,

    /// <summary>The tool reported that the alert cleared.</summary>
    Cleared,
}
