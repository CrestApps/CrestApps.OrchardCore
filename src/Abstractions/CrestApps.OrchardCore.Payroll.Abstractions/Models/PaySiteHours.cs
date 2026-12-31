namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// Hours of a pay at one place.
/// </summary>
public sealed class PaySiteHours
{
    /// <summary>
    /// Gets or sets the site team the hours were recorded at, or <see langword="null"/> for the person's own site.
    /// </summary>
    public string SiteTeamId { get; set; }

    /// <summary>
    /// Gets or sets the hours paid, leave included.
    /// </summary>
    public decimal Hours { get; set; }

    /// <summary>
    /// Gets or sets the hours worked.
    /// </summary>
    public decimal Worked { get; set; }
}
