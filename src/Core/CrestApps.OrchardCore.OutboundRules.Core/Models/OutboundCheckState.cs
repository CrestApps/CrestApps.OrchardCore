namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// How far a check of many contacts is.
/// </summary>
public enum OutboundCheckState
{
    /// <summary>
    /// It waits to start or goes on.
    /// </summary>
    Running,

    /// <summary>
    /// Every contact was checked.
    /// </summary>
    Done,

    /// <summary>
    /// It ended without checking every contact.
    /// </summary>
    Failed,
}
