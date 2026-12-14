using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Skills.Core.Models;

/// <summary>
/// The day a person came under a required certification that counts its due day from it. The daily check records
/// it, and removes it when the person no longer comes under the requirement.
/// </summary>
public sealed class RequiredCertificationCoverage : CatalogItem
{
    /// <summary>
    /// Gets or sets the requirement.
    /// </summary>
    public string RequirementId { get; set; }

    /// <summary>
    /// Gets or sets the user.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the local day the person came under the requirement.
    /// </summary>
    public DateOnly CoveredOn { get; set; }
}
