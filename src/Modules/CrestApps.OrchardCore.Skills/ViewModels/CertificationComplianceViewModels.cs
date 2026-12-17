using CrestApps.OrchardCore.Skills.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Skills.ViewModels;

/// <summary>
/// The people a required certification applies to, with their standing.
/// </summary>
public class CertificationComplianceViewModel
{
    /// <summary>
    /// Gets or sets the requirement.
    /// </summary>
    [BindNever]
    public RequiredCertification Requirement { get; set; }

    /// <summary>
    /// Gets or sets the name of the certification it requires.
    /// </summary>
    [BindNever]
    public string CertificationName { get; set; }

    /// <summary>
    /// Gets or sets the state shown, or empty for everyone.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets how many people meet the requirement, have time left, have a certificate expiring and miss it.
    /// </summary>
    [BindNever]
    public IDictionary<CertificationComplianceState, int> Counts { get; set; } = new Dictionary<CertificationComplianceState, int>();

    /// <summary>
    /// Gets or sets the rows.
    /// </summary>
    [BindNever]
    public AdminListContext List { get; set; }

    /// <summary>
    /// Gets or sets the states to filter by.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> StateOptions { get; set; } = [];
}

/// <summary>
/// A row of the compliance list: one person and their standing.
/// </summary>
public class CertificationComplianceRow
{
    /// <summary>
    /// Gets or sets the standing.
    /// </summary>
    public RequiredCertificationStanding Standing { get; set; }

    /// <summary>
    /// Gets or sets the person's name.
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the person's user name.
    /// </summary>
    public string UserName { get; set; }
}
