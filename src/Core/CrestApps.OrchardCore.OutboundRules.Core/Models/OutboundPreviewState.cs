namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// How far the check of a campaign is.
/// </summary>
public enum OutboundPreviewState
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
