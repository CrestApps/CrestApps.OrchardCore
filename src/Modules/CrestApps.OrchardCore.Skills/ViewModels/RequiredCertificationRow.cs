using CrestApps.OrchardCore.Skills.Models;

namespace CrestApps.OrchardCore.Skills.ViewModels;

/// <summary>
/// A row of the required certification list.
/// </summary>
public class RequiredCertificationRow
{
    /// <summary>
    /// Gets or sets the requirement.
    /// </summary>
    public RequiredCertification Requirement { get; set; }

    /// <summary>
    /// Gets or sets the name of the certification it requires; <see langword="null"/> when it was deleted.
    /// </summary>
    public string CertificationName { get; set; }
}
