using CrestApps.OrchardCore.SiteLimits.Models;

namespace CrestApps.OrchardCore.SiteLimits.ViewModels;

/// <summary>
/// What the site uses of one kind of limit.
/// </summary>
public class SiteUsageViewModel
{
    /// <summary>
    /// Gets or sets the kind of limit.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the name people see.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what is counted, and what happens at the limit.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets what is used, or <see langword="null"/> when nothing counts it.
    /// </summary>
    public string Used { get; set; }

    /// <summary>
    /// Gets or sets the limit, or <see langword="null"/> when there is none.
    /// </summary>
    public string Limit { get; set; }

    /// <summary>
    /// Gets or sets how much of the limit is used, in percent, at most 100.
    /// </summary>
    public int Percent { get; set; }

    /// <summary>
    /// Gets or sets how much of the limit is used.
    /// </summary>
    public SiteUsageLevel Level { get; set; }

    /// <summary>
    /// Gets or sets the last day of the exception that gives the limit.
    /// </summary>
    public DateOnly? RaisedUntil { get; set; }
}
