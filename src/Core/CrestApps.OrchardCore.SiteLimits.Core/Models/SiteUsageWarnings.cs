using CrestApps.OrchardCore.SiteLimits.Models;
using OrchardCore.Data.Documents;

namespace CrestApps.OrchardCore.SiteLimits.Core.Models;

/// <summary>
/// The level administrators were last told of, by kind, so each is told once.
/// </summary>
public sealed class SiteUsageWarnings : Document
{
    /// <summary>
    /// Gets or sets the levels.
    /// </summary>
    public Dictionary<string, SiteUsageLevel> Levels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
